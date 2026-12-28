using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Nova.Abstractions.Data.Models;
using Nova.Abstractions.Hardware;
using Nova.Abstractions.Machine.Interfaces;
using Nova.Abstractions.Services;

namespace Nova.ViewModels.Pages.Recipe
{
    /// <summary>
    /// The Setting page's CNC tab, "Jog &amp; Teach" view (it was the Recipe page's CNC tab; hosted by
    /// <see cref="Nova.ViewModels.Pages.Audio.CncTabViewModel"/>). A CNC channel is selected (Data\CncRecipe.json), its
    /// X1, Y1, Z1, X2, Z2 (linear) and B, C (rotational) axes jog while their buttons are
    /// held, their live positions are shown, and the channel's recipe - a table of the
    /// positions named in the file (Safe_Pos, Pos1), four columns per axis: position, speed,
    /// acceleration, deceleration - is typed, its positions also taught row by row from the
    /// live ones, and saved. Save also writes the channel's recipe into its CNC recipe in the
    /// PLC (IPlcRecipeService).
    /// Every view jogs all seven axes. The Jog &amp; Teach table has X1, Y1, Z1, B and C; X2 and Z2
    /// are on the Pre-Inspection and Post-Inspection tables (<see cref="CncPreInspectionViewModel"/>,
    /// <see cref="CncPostInspectionViewModel"/>): each has one table of its own for both channels,
    /// written to one PLC recipe table for that view, and shows both channels' live X2
    /// and Z2. Jog and Teach there use the selected channel, which cannot be changed on them.
    /// </summary>
    public partial class CNCRecipeViewModel : ObservableObject, Nova.ViewModels.Common.IEditableTab, Nova.ViewModels.Common.IActivatableTab
    {
        /// <summary>The axes that belong to a CNC channel rather than being a servo of their own.</summary>
        private readonly HashSet<string> _cncAxisIds;

        private readonly IRecipeService _recipeService;
        private readonly IDialogService _dialogService;
        private readonly IPlcRecipeService _plcRecipeService;
        private readonly IMachineOrchestrator _orchestrator;
        private readonly ICncHmiLauncher _cncHmi;
        private readonly Dictionary<string, IAxis> _axesById;

        /// <summary>The inspection tab this is; null for Jog &amp; Teach.</summary>
        private readonly CncInspectionStage? _stage;

        private List<CncChannelRecipe> _channels = new List<CncChannelRecipe>();
        private bool _isActive;

        /// <summary>The live status of the channel's axes, followed while the tab is on screen.</summary>
        private List<IDisposable> _following = new List<IDisposable>();

        /// <summary>The axis jogging now, set before the jog starts so a release during the start still stops it.</summary>
        private IAxis _joggingAxis;

        /// <summary>Raised by every release: a press still enabling the axes when the key is let go does not jog.</summary>
        private int _jogReleases;

        public string Title => "CNC";

        public ObservableCollection<string> Channels { get; } = new ObservableCollection<string>();

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(RecipeName))]
        private string _selectedChannel;

        /// <summary>Whose recipe the table is: the channel's, or the inspection view's one table for both.</summary>
        public string RecipeName => _stage == null ? SelectedChannel
            : _stage == CncInspectionStage.PreInspection ? "Pre-Inspection" : "Post-Inspection";

        /// <summary>X2 and Z2 of every channel, the live tiles of an inspection view; replaced whole on reload.</summary>
        private CncAxisItem[] _bothChannels = new CncAxisItem[0];

        /// <summary>The live position tiles under their headings; replaced whole on reload.</summary>
        private CncLiveGroup[] _liveGroups;

        /// <summary>The channel's axes in <see cref="CncChannelRecipe.AxisNames"/> order. Fixed: only their values change.</summary>
        public IReadOnlyList<CncAxisItem> Axes { get; }

        /// <summary>The axes of this view's recipe table: what it shows there, teaches and saves.</summary>
        public IReadOnlyList<CncAxisItem> ShownAxes { get; }

        /// <summary>
        /// The live position tiles: the channel's seven axes on Jog &amp; Teach, without a
        /// heading; X2 and Z2 of both channels on an inspection view, under each channel's name.
        /// </summary>
        public IReadOnlyList<CncLiveGroup> LiveGroups => _liveGroups;

        public CncAxisItem X1 => Axes[0];
        public CncAxisItem Y1 => Axes[1];
        public CncAxisItem Z1 => Axes[2];
        public CncAxisItem B => Axes[3];
        public CncAxisItem C => Axes[4];
        public CncAxisItem X2 => Axes[5];
        public CncAxisItem Z2 => Axes[6];

        /// <summary>Jog speed, mm/s for the linear axes and deg/s for B, C; refused above the axis parameter speed.</summary>
        [ObservableProperty]
        private string _jogSpeed = "10";

        // ---- Recipe table: Position (named in the file, read-only), then four columns per axis ----
        public ObservableCollection<DynamicColumnSchema> Columns { get; }
        public ObservableCollection<DynamicGridRow> Rows { get; } = new ObservableCollection<DynamicGridRow>();

        [ObservableProperty]
        private DynamicGridRow _selectedRow;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(CanEdit))]
        [NotifyPropertyChangedFor(nameof(IsReadOnlyMode))]
        private bool _isEditing;

        public bool CanEdit => !IsEditing;

        /// <summary>Read by DynamicGridHelper's value cells: locked until Edit or Teach.</summary>
        public bool IsReadOnlyMode => !IsEditing;

        private const string PositionColumn = "Position";

        // Fixed value widths: 28 value columns do not fit the card, so the table scrolls sideways.
        // The position column's is its least: the view widens it to its longest name.
        private const double PositionColumnWidth = 110;
        private const double ValueColumnWidth = 80;

        // The view's row of axis names over the table is sized from this, to sit on the columns.
        public double AxisGroupWidth => 4 * ValueColumnWidth;

        public CNCRecipeViewModel(
            IRecipeService recipeService,
            IDialogService dialogService,
            IAxisService axisService,
            IAxisMonitorService axisMonitor,
            IPlcRecipeService plcRecipeService,
            IMachineOrchestrator orchestrator,
            // The axes of the CNC channels themselves (CNC1_X1, ...), jogged through their channel.
            ICncAxisProvider cncAxes = null,
            // Beckhoff's CNC HMI, started from the button on this tab; without it the button is disabled.
            ICncHmiLauncher cncHmi = null,
            // RMS replaces the recipe files while this view keeps what it read.
            IRmsSyncService rms = null)
            : this(null, recipeService, dialogService, axisService, axisMonitor, plcRecipeService, orchestrator, cncAxes, cncHmi, rms)
        {
        }

        protected CNCRecipeViewModel(
            CncInspectionStage? stage,
            IRecipeService recipeService,
            IDialogService dialogService,
            IAxisService axisService,
            IAxisMonitorService axisMonitor,
            IPlcRecipeService plcRecipeService,
            IMachineOrchestrator orchestrator,
            ICncAxisProvider cncAxes,
            ICncHmiLauncher cncHmi,
            IRmsSyncService rms)
        {
            _stage = stage;
            _cncHmi = cncHmi;
            _recipeService = recipeService ?? throw new ArgumentNullException(nameof(recipeService));
            _dialogService = dialogService ?? throw new ArgumentNullException(nameof(dialogService));
            _plcRecipeService = plcRecipeService ?? throw new ArgumentNullException(nameof(plcRecipeService));
            _orchestrator = orchestrator ?? throw new ArgumentNullException(nameof(orchestrator));
            if (axisService == null) throw new ArgumentNullException(nameof(axisService));
            if (axisMonitor == null) throw new ArgumentNullException(nameof(axisMonitor));

            _cncAxisIds = new HashSet<string>(
                (cncAxes != null && cncAxes.Axes != null ? cncAxes.Axes : new IAxis[0]).Select(a => a.ComponentId),
                StringComparer.OrdinalIgnoreCase);

            _axesById = (axisService.GetAllAxes() ?? new IAxis[0])
                .Concat(cncAxes != null && cncAxes.Axes != null ? cncAxes.Axes : new IAxis[0])
                .Where(axis => axis != null && !string.IsNullOrWhiteSpace(axis.ComponentId))
                .GroupBy(axis => axis.ComponentId, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);

            Axes = CncChannelRecipe.AxisNames.Select(name => new CncAxisItem(name)).ToList();

            IReadOnlyList<string> shown = stage == null ? CncChannelRecipe.TeachAxisNames : CncChannelRecipe.InspectionAxisNames;
            ShownAxes = Axes.Where(item => shown.Contains(item.Name)).ToList();
            _liveGroups = new[] { new CncLiveGroup(null, Axes) };

            // The axes of the live position tiles, each with its four values. The axis name is
            // not in the column titles: the view shows it once, over the axis's four columns.
            Columns = new ObservableCollection<DynamicColumnSchema>
            {
                new DynamicColumnSchema { Key = PositionColumn, Title = "Position", IsReadOnly = true, IsIdentifier = true, DataType = ColumnDataType.Text, Width = PositionColumnWidth },
            };
            foreach (CncAxisItem axis in ShownAxes)
            {
                Columns.Add(ValueColumn(axis.Name, "Pos", ColumnDataType.Numeric));
                Columns.Add(ValueColumn(CncChannelRecipe.SpeedColumn(axis.Name), "Speed", ColumnDataType.NonNegative));
                Columns.Add(ValueColumn(CncChannelRecipe.AccelerationColumn(axis.Name), "Acc", ColumnDataType.NonNegative));
                Columns.Add(ValueColumn(CncChannelRecipe.DecelerationColumn(axis.Name), "Dec", ColumnDataType.NonNegative));
            }

            axisMonitor.AxisStatusUpdated += OnAxisStatusUpdated;

            LoadChannels();

            if (rms != null)
            {
                SynchronizationContext ui = SynchronizationContext.Current;
                rms.RecipeInstalled += (sender, e) =>
                {
                    // Raised on RMS's thread; the table is the UI thread's.
                    if (ui == null)
                        ReloadRecipe();
                    else
                        ui.Post(_ => ReloadRecipe(), null);
                };
            }
        }

        // ---- Beckhoff CNC HMI -------------------------------------------------

        /// <summary>True when this machine has a CNC HMI launcher; the button is disabled without one.</summary>
        public bool CanOpenCncHmi => _cncHmi != null;

        /// <summary>Where this machine looks for the CNC HMI, for the button's tooltip.</summary>
        public string CncHmiToolTip => _cncHmi == null
            ? "The CNC HMI is not available."
            : "Open Beckhoff's CNC HMI (" + _cncHmi.ExePath + "). It runs in its own window; if it is already running it is brought to the front.";

        /// <summary>
        /// Starts Beckhoff's CNC HMI, or brings it forward when it is already running. This tab
        /// stays as it is - manual mode stays held while it is on screen - and the CNC HMI works
        /// through the PLC like any other client, so the PLC's own interlocks still apply.
        /// </summary>
        [RelayCommand]
        private async Task OpenCncHmi()
        {
            if (_cncHmi == null)
                return;

            try
            {
                CncHmiLaunchResult result = await Task.Run(() => _cncHmi.Launch());
                if (!result.Success)
                    _dialogService.ShowError(result.Message, "CNC HMI");
            }
            catch (Exception ex)
            {
                _dialogService.ShowError("The CNC HMI could not be started: " + ex.Message, "CNC HMI");
            }
        }

        partial void OnSelectedChannelChanged(string value)
        {
            StopJogCommand.Execute(null);
            ShowChannel(value);
        }

        /// <summary>The channel the CNC tab asked for (<see cref="SelectPlcChannel"/>); 0 = none asked, the first is shown.</summary>
        private int _plcChannel;

        /// <summary>Shows the channel whose "PlcChannel" in Data\CncChannel{n}Recipe.csv is <paramref name="number"/> (the CNC tab's selector).</summary>
        public void SelectPlcChannel(int number)
        {
            _plcChannel = number;

            // No entry for that channel: show none - no rows, every jog key disabled - rather than
            // leave the previous channel's axes under the new channel's name.
            CncChannelRecipe channel = _channels.FirstOrDefault(c => c.PlcChannel == number);
            string name = channel != null ? channel.Name : null;
            if (!string.Equals(name, SelectedChannel, StringComparison.OrdinalIgnoreCase))
                SelectedChannel = name;
        }

        /// <summary>
        /// The tab came on screen: manual mode on - the PLC takes jog commands from the HMI
        /// only in MANUAL - and the channel's axes followed.
        /// </summary>
        public void Activate()
        {
            if (_isActive)
                return;

            _isActive = true;
            _orchestrator.SetManualMode(true);
            FollowAxes();
        }

        /// <summary>The tab left the screen: manual mode let go, as the Gantry tab does.</summary>
        public void Deactivate()
        {
            if (!_isActive)
                return;

            _isActive = false;
            StopJogCommand.Execute(null);
            _orchestrator.SetManualMode(false);
            foreach (IDisposable following in _following)
                following.Dispose();
            _following = new List<IDisposable>();
        }

        /// <summary>Leaving the tab abandons the edit: relock and reload, so the next visit shows the saved recipe.</summary>
        public void CancelEdit()
        {
            if (!IsEditing)
                return;

            IsEditing = false;
            LoadChannels();
        }

        /// <summary>The recipe file was replaced (RMS): drops an edit and reads it again.</summary>
        public void ReloadRecipe()
        {
            IsEditing = false;
            LoadChannels();
        }

        private void LoadChannels()
        {
            string selected = SelectedChannel;

            try
            {
                _channels = _recipeService.LoadCncRecipe().ToList();

                // An inspection view has one table for both channels in place of each one's own.
                if (_stage != null)
                {
                    List<CncPositionRecipe> table = _recipeService.LoadCncInspectionRecipe(_stage.Value).ToList();
                    _channels = _channels.Select(c => WithPositions(c, table)).ToList();
                }
            }
            catch (Exception ex)
            {
                _channels = new List<CncChannelRecipe>();
                _dialogService.ShowWarning(ex.Message, "CNC Recipe");
            }

            Channels.Clear();
            foreach (CncChannelRecipe channel in _channels)
                Channels.Add(channel.Name);

            if (_stage != null)
            {
                _liveGroups = _channels
                    .OrderBy(channel => channel.PlcChannel)
                    .Select(channel => new CncLiveGroup(channel.Name, CncChannelRecipe.InspectionAxisNames.Select(name =>
                    {
                        var item = new CncAxisItem(name);
                        MapAxis(item, channel);
                        return item;
                    }).ToArray()))
                    .ToArray();
                _bothChannels = _liveGroups.SelectMany(group => group.Axes).ToArray();
                OnPropertyChanged(nameof(LiveGroups));
            }

            // Driven by the CNC tab: its channel, or none; otherwise the one shown before, or the first.
            string next = _plcChannel >= 1
                ? _channels.Where(c => c.PlcChannel == _plcChannel).Select(c => c.Name).FirstOrDefault()
                : Channels.FirstOrDefault(name => string.Equals(name, selected, StringComparison.OrdinalIgnoreCase)) ?? Channels.FirstOrDefault();

            // The same channel again still reloads its positions, which the setter would skip.
            if (string.Equals(next, SelectedChannel, StringComparison.Ordinal))
                ShowChannel(next);
            else
                SelectedChannel = next;
        }

        /// <summary>Puts the channel's servos and saved positions on screen, and follows its axes.</summary>
        private void ShowChannel(string channelName)
        {
            CncChannelRecipe channel = FindChannel(channelName);

            int selectedIndex = SelectedRow != null ? Rows.IndexOf(SelectedRow) : 0;
            Rows.Clear();
            foreach (CncPositionRecipe position in channel?.Positions ?? new List<CncPositionRecipe>())
            {
                var cells = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { [PositionColumn] = position.Name ?? string.Empty };
                foreach (string axis in ShownAxes.Select(item => item.Name))
                {
                    double value = 0d;
                    position.Values?.TryGetValue(axis, out value);
                    CncAxisMotion motion = null;
                    position.Motion?.TryGetValue(axis, out motion);

                    cells[axis] = FormatPosition(value);
                    cells[CncChannelRecipe.SpeedColumn(axis)] = FormatPosition(motion?.Speed ?? 0d);
                    cells[CncChannelRecipe.AccelerationColumn(axis)] = FormatPosition(motion?.Acceleration ?? 0d);
                    cells[CncChannelRecipe.DecelerationColumn(axis)] = FormatPosition(motion?.Deceleration ?? 0d);
                }

                Rows.Add(new DynamicGridRow(cells, Columns));
            }

            // Reloading after Save or Cancel keeps the operator on the row they were on.
            SelectedRow = Rows.Count == 0 ? null : Rows[Math.Max(0, Math.Min(selectedIndex, Rows.Count - 1))];

            foreach (CncAxisItem item in Axes)
                MapAxis(item, channel);

            FollowAxes();
        }

        /// <summary>Gives the item the channel's servo for its axis, and where that stands now.</summary>
        private void MapAxis(CncAxisItem item, CncChannelRecipe channel)
        {
            CncAxisRecipe saved = FindAxis(channel, item.Name);
            item.Servo = (saved?.Servo ?? string.Empty).Trim();
            item.IsMapped = GetAxis(item.Servo) != null;

            // The monitor reports an axis when its status changes, which for one standing
            // still may be never, so start from what it has now.
            item.LivePosition = item.IsMapped ? ReadAxis(GetAxis(item.Servo))?.ActualPosition ?? 0d : 0d;
        }

        /// <summary>
        /// Where the axis stands, or null when that cannot be read. Screens are filled from here on
        /// the UI thread, where an exception would close the HMI.
        /// </summary>
        private static AxisStatusSnapshot ReadAxis(IAxis axis)
        {
            try
            {
                return axis?.ReadStatus();
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>
        /// Follows the channel's mapped axes. The new set is followed before the old one is
        /// let go, so an axis in both stays subscribed.
        /// </summary>
        private void FollowAxes()
        {
            if (!_isActive)
                return;

            List<IDisposable> previous = _following;
            _following = Axes
                .Concat(_bothChannels)
                .Where(item => item.IsMapped)
                .Select(item => item.Servo)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Select(servo => Follow(GetAxis(servo) as ILiveStatus))
                .Where(following => following != null)
                .ToList();

            foreach (IDisposable following in previous)
                following.Dispose();
        }

        /// <summary>Follows one axis; one that cannot be followed shows no live position, the others do.</summary>
        private static IDisposable Follow(ILiveStatus axis)
        {
            try
            {
                return axis?.FollowStatus();
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>Raised on a background thread: only sets scalar properties.</summary>
        private void OnAxisStatusUpdated(object sender, AxisStatusSnapshot snapshot)
        {
            if (snapshot == null || string.IsNullOrWhiteSpace(snapshot.ComponentId))
                return;

            foreach (CncAxisItem item in Axes.Concat(_bothChannels))
            {
                if (item.IsMapped && string.Equals(item.Servo, snapshot.ComponentId, StringComparison.OrdinalIgnoreCase))
                    item.LivePosition = snapshot.ActualPosition;
            }
        }

        // ==================================================================
        // Teach / Edit / Save
        // ==================================================================

        [RelayCommand]
        private void Edit()
        {
            if (FindChannel(SelectedChannel) == null)
            {
                _dialogService.ShowInfo("No CNC channel is configured in Data\\CncChannel*Recipe.csv.", "CNC");
                return;
            }

            IsEditing = true;
        }

        /// <summary>
        /// Copies the live position of every mapped axis into the selected row; unmapped axes
        /// keep their value. Teach starts the edit itself, so jog - Teach - Save needs no Edit
        /// in between; nothing is kept until Save.
        /// </summary>
        [RelayCommand]
        private void Teach()
        {
            if (FindChannel(SelectedChannel) == null)
            {
                _dialogService.ShowInfo("No CNC channel is configured in Data\\CncChannel*Recipe.csv.", "CNC");
                return;
            }

            DynamicGridRow row = SelectedRow;
            if (row == null)
            {
                _dialogService.ShowInfo("Select a position to teach.", "CNC");
                return;
            }

            List<CncAxisItem> mapped = ShownAxes.Where(item => item.IsMapped).ToList();
            if (mapped.Count == 0)
            {
                _dialogService.ShowInfo("No axis of " + SelectedChannel + " is mapped to a servo in Data\\CncChannel*Recipe.csv.", "CNC");
                return;
            }

            // An axis released for a swap is in no channel and shows 0: that is not a position to teach.
            List<string> missing = mapped.Where(item => ReadAxis(GetAxis(item.Servo))?.HasPosition != true).Select(item => item.Name).ToList();
            if (missing.Count > 0)
            {
                _dialogService.ShowError("The PLC reports no position for " + string.Join(", ", missing) + " of " + SelectedChannel
                    + " (released from the channel, or the PLC is not reachable). Nothing was taught.", "CNC");
                return;
            }

            IsEditing = true;
            foreach (CncAxisItem item in mapped)
                row[item.Name] = FormatPosition(item.LivePosition);
        }

        [RelayCommand]
        private async Task Save()
        {
            CncChannelRecipe channel = FindChannel(SelectedChannel);
            if (!IsEditing || channel == null)
                return;

            if (Rows.Any(r => r.HasErrors))
            {
                _dialogService.ShowError("Please correct invalid values before saving.", "CNC");
                return;
            }

            // The rows as saved positions; a blank cell is 0. Only this view's axes come from
            // the table: the others keep what was saved, as the table has no cells for them.
            var positions = new List<CncPositionRecipe>(Rows.Count);
            for (int index = 0; index < Rows.Count; index++)
            {
                DynamicGridRow row = Rows[index];
                CncPositionRecipe saved = channel.Positions[index];
                var position = new CncPositionRecipe
                {
                    Name = row[PositionColumn],
                    Values = new Dictionary<string, double>(saved.Values, StringComparer.OrdinalIgnoreCase),
                    Motion = new Dictionary<string, CncAxisMotion>(saved.Motion, StringComparer.OrdinalIgnoreCase),
                };
                foreach (string axis in ShownAxes.Select(item => item.Name))
                {
                    if (!TryReadCell(row, axis, out double value)
                        || !TryReadCell(row, CncChannelRecipe.SpeedColumn(axis), out double speed)
                        || !TryReadCell(row, CncChannelRecipe.AccelerationColumn(axis), out double acceleration)
                        || !TryReadCell(row, CncChannelRecipe.DecelerationColumn(axis), out double deceleration))
                    {
                        return;
                    }

                    position.Values[axis] = value;
                    position.Motion[axis] = new CncAxisMotion { Speed = speed, Acceleration = acceleration, Deceleration = deceleration };
                }

                positions.Add(position);
            }

            if (!_dialogService.Confirm("Do you want to save the data?", "Confirmation"))
                return;

            // The saved channels with this one's positions replaced - every channel's on an
            // inspection view, which has one table for both; the in-memory list is only taken
            // over once the file is written.
            List<CncChannelRecipe> updated = _channels
                .Select(c => _stage != null || ReferenceEquals(c, channel) ? WithPositions(c, positions) : c)
                .ToList();

            RecipeSaveResult result;
            try
            {
                result = _stage == null
                    ? _recipeService.SaveCncRecipe(updated)
                    : _recipeService.SaveCncInspectionRecipe(_stage.Value, positions);
            }
            catch (Exception ex)
            {
                _dialogService.ShowError("The CNC recipe could not be saved: " + ex.Message, "CNC");
                return;
            }

            if (!result.IsSaved && !result.IsNoChanges)
            {
                _dialogService.ShowInfo(result.Message, "CNC");
                return;
            }

            _channels = updated;
            IsEditing = false;

            // The PLC does not keep the CNC recipe, so it is written on every Save - also when
            // nothing changed, which resends positions the PLC lost.
            string channelName = channel.Name;
            try
            {
                if (_stage == null)
                    await _plcRecipeService.WriteCncRecipeAsync(channelName);
                else
                    await _plcRecipeService.WriteCncInspectionRecipeAsync(_stage.Value);

                _dialogService.ShowInfo(result.Message + "\nWritten to the PLC.", "CNC");
            }
            catch (Exception ex)
            {
                _dialogService.ShowError(result.Message + "\nNot written to the PLC: " + ex.Message, "CNC");
            }
        }

        /// <summary>A copy of the channel, its axis mapping in AxisNames order, with the new positions.</summary>
        private static CncChannelRecipe WithPositions(CncChannelRecipe channel, List<CncPositionRecipe> positions)
        {
            return new CncChannelRecipe
            {
                Name = channel.Name,
                PlcChannel = channel.PlcChannel,
                Axes = CncChannelRecipe.AxisNames
                    .Select(name => new CncAxisRecipe { Axis = name, Servo = FindAxis(channel, name)?.Servo ?? string.Empty })
                    .ToList(),
                Positions = positions,
            };
        }

        // ==================================================================
        // Jog
        // ==================================================================

        [RelayCommand]
        private Task JogPositive(CncAxisItem axis) => StartJogAsync(axis, true);

        [RelayCommand]
        private Task JogNegative(CncAxisItem axis) => StartJogAsync(axis, false);

        [RelayCommand]
        private async Task StopJog()
        {
            _jogReleases++;
            IAxis axis = _joggingAxis;
            _joggingAxis = null;
            if (axis == null)
                return;

            try
            {
                // Jog bits off: the PLC stops the axis.
                await axis.JogStopAsync();
            }
            catch (Exception ex)
            {
                _dialogService.ShowError("The jog could not be released - the axis may still be moving. Use the E-stop if it is: " + ex.Message, "CNC");
            }
        }

        private async Task StartJogAsync(CncAxisItem item, bool forward)
        {
            if (item == null)
                return;

            IAxis axis = item.IsMapped ? GetAxis(item.Servo) : null;
            if (axis == null)
            {
                _dialogService.ShowError("Axis " + item.Name + " of " + SelectedChannel + " is not mapped to a servo.", "CNC");
                return;
            }

            if (!TryParse(JogSpeed, out double speed) || speed <= 0d)
            {
                _dialogService.ShowError("Please enter a valid speed.", "CNC");
                return;
            }

            int releasesAtPress = _jogReleases;
            AxisStatusSnapshot status = ReadAxis(axis);
            if (status == null || !status.IsEnabled)
            {
                // A CNC axis is switched on here by jogging it - this axis only, the others stay
                // as they are; a servo is enabled on its own tab.
                if (!_cncAxisIds.Contains(axis.ComponentId) || !await axis.EnableAsync())
                {
                    _dialogService.ShowError("Servo is disabled for axis " + item.Servo + "."
                        + (_cncAxisIds.Contains(axis.ComponentId) ? " It could not be enabled: the reason is in the error log." : string.Empty), "CNC");
                    return;
                }
            }

            if (status != null && status.SpeedLimit > 0d && speed > status.SpeedLimit)
            {
                _dialogService.ShowError("Please enter speed greater than 0 and less than axis parameter speed ("
                    + status.SpeedLimit.ToString("0.##", CultureInfo.InvariantCulture) + ").", "CNC");
                return;
            }

            // Let go while the axes were being enabled: no jog.
            if (_jogReleases != releasesAtPress)
                return;

            _joggingAxis = axis;
            try
            {
                await axis.JogStartAsync(forward, speed);
            }
            catch (Exception ex)
            {
                // The PLC did not take the jog: say why, and leave no key held.
                _joggingAxis = null;
                try { await axis.JogStopAsync(); } catch (Exception) { }
                _dialogService.ShowError("Axis " + item.Name + " could not be jogged: " + ex.Message, "CNC");
            }
        }

        // ==================================================================
        // Helpers
        // ==================================================================

        private static DynamicColumnSchema ValueColumn(string key, string title, ColumnDataType type)
        {
            return new DynamicColumnSchema { Key = key, Title = title, DataType = type, Width = ValueColumnWidth };
        }

        /// <summary>The cell's number, a blank cell 0; says which cell when it is not a number.</summary>
        private bool TryReadCell(DynamicGridRow row, string key, out double value)
        {
            value = 0d;
            string raw = (row[key] ?? string.Empty).Trim();
            if (raw.Length == 0 || TryParse(raw, out value))
                return true;

            _dialogService.ShowError("Please enter a valid " + key + " value for " + row[PositionColumn] + ".", "CNC");
            return false;
        }

        private CncChannelRecipe FindChannel(string channelName)
        {
            return _channels.FirstOrDefault(c => string.Equals(c.Name, channelName, StringComparison.OrdinalIgnoreCase));
        }

        private static CncAxisRecipe FindAxis(CncChannelRecipe channel, string axisName)
        {
            return channel?.Axes?.FirstOrDefault(a => string.Equals((a.Axis ?? string.Empty).Trim(), axisName, StringComparison.OrdinalIgnoreCase));
        }

        private IAxis GetAxis(string axisId)
        {
            if (string.IsNullOrWhiteSpace(axisId))
                return null;

            return _axesById.TryGetValue(axisId, out IAxis axis) ? axis : null;
        }

        private static bool TryParse(string raw, out double value)
        {
            return double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out value)
                || double.TryParse(raw, NumberStyles.Float, CultureInfo.CurrentCulture, out value);
        }

        private static string FormatPosition(double value)
            => value.ToString("0.###", CultureInfo.InvariantCulture);
    }
}
