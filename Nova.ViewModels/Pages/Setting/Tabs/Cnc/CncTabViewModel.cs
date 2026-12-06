using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using Nova.Abstractions.Machine.Interfaces;
using Nova.Abstractions.Services;
using Nova.ViewModels.Pages.Recipe;

namespace Nova.ViewModels.Pages.Audio
{
    /// <summary>
    /// The Setting page's CNC tab, beside Manual: the PLC's CNC channel interface
    /// (GVL_Channel_Interface) for the two dispensing stations. One channel selector over five
    /// views - Control (mode, cycle, reset, feed override, program, MDI, jog), Axes (status and
    /// single-axis moves, reference), M-Codes, VE Variables, and Jog &amp; Teach (the channel's
    /// positions, taught from the live axes and written to the PLC's recipe; it was the Recipe
    /// page's CNC tab).
    /// </summary>
    /// <remarks>
    /// Like the Manual tab it holds the machine in manual mode while it is on screen, cannot be
    /// opened while the auto sequence runs, and follows the channel's status only while shown.
    /// </remarks>
    public sealed partial class CncTabViewModel : SettingsTabBase
    {
        public const string ControlView = "Control";
        public const string AxesView = "Axes";
        public const string MCodesView = "M-Codes";
        public const string VeView = "VE Variables";
        public const string TeachView = "Jog & Teach";

        private readonly IMachineOrchestrator _orchestrator;
        private bool _isShown;

        public override string Title => "CNC";

        public CncChannelViewModel Channel { get; }

        /// <summary>The channel's positions, jog pad and teach (the former Recipe &gt; CNC tab); null without a recipe service.</summary>
        public CNCRecipeViewModel Positions { get; }

        public bool HasPositions => Positions != null;

        public IReadOnlyList<string> Views { get; } = new[] { ControlView, AxesView, MCodesView, VeView, TeachView };

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(IsControlView), nameof(IsAxesView), nameof(IsMCodesView), nameof(IsVeView), nameof(IsTeachView))]
        private string _selectedView = ControlView;

        public bool IsControlView => SelectedView == ControlView;
        public bool IsAxesView => SelectedView == AxesView;
        public bool IsMCodesView => SelectedView == MCodesView;
        public bool IsVeView => SelectedView == VeView;
        public bool IsTeachView => SelectedView == TeachView;

        public ObservableCollection<CncOption<int>> ChannelOptions { get; } = new ObservableCollection<CncOption<int>>();

        [ObservableProperty]
        private CncOption<int> _selectedChannel;

        public CncTabViewModel(
            ICncChannelService service,
            IDialogService dialog,
            IMachineOrchestrator orchestrator,
            CNCRecipeViewModel positions = null,
            IRecipeService recipes = null)
        {
            _orchestrator = orchestrator;
            Channel = new CncChannelViewModel(service, dialog, orchestrator);
            Positions = positions;

            // The channels the symbol map gives, named as Data\CncRecipe.json names them.
            Dictionary<int, string> names = new Dictionary<int, string>();
            try
            {
                if (recipes != null)
                {
                    foreach (var recipe in recipes.LoadCncRecipe())
                    {
                        if (recipe != null && recipe.PlcChannel >= 1 && !names.ContainsKey(recipe.PlcChannel))
                            names[recipe.PlcChannel] = recipe.Name;
                    }
                }
            }
            catch (System.Exception)
            {
                // The positions view says what is wrong with the file; the channels keep their numbers.
            }

            foreach (int number in service != null ? service.Channels : (IReadOnlyList<int>)new int[0])
            {
                string name;
                ChannelOptions.Add(new CncOption<int>(number, names.TryGetValue(number, out name) && !string.IsNullOrWhiteSpace(name) ? name : "Channel " + number));
            }

            SelectedChannel = ChannelOptions.FirstOrDefault();
        }

        partial void OnSelectedChannelChanged(CncOption<int> value)
        {
            int number = value != null ? value.Value : 0;
            Channel.ShowChannel(number);
            Positions?.SelectPlcChannel(number);
        }

        /// <summary>The tab came on screen: manual mode on, the channel's status and axes followed.</summary>
        public override void OnShown()
        {
            if (_isShown)
                return;

            _isShown = true;

            // The positions view takes manual mode itself (the PLC takes jog commands only in MANUAL).
            if (Positions != null)
                Positions.Activate();
            else
                _orchestrator?.SetManualMode(true);

            Channel.Activate();
        }

        /// <summary>The tab left the screen: any jog released, manual mode let go, edits dropped.</summary>
        public override void OnHidden()
        {
            if (!_isShown)
                return;

            _isShown = false;
            Channel.Deactivate();

            if (Positions != null)
            {
                Positions.CancelEdit();
                Positions.Deactivate();
            }
            else
            {
                _orchestrator?.SetManualMode(false);
            }
        }
    }
}
