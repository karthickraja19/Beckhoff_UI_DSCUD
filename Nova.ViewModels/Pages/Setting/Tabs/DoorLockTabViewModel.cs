using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Nova.Abstractions.Hardware;
using Nova.Abstractions.Services;

namespace Nova.ViewModels.Pages.Audio
{
    /// <summary>One door lock output of Data\Config.csv.</summary>
    public partial class DoorLockRow : ObservableObject
    {
        public DoorLockRow(int bit, string name, string address, string label)
        {
            Bit = bit;
            Name = name;
            Address = address;
            Label = label;
        }

        public int Bit { get; }

        /// <summary>The point's name in Data\Config.csv, e.g. Stn1_Frnt_Dr_Switch_Unlock.</summary>
        public string Name { get; }

        /// <summary>The wiring address, e.g. Y0-07.</summary>
        public string Address { get; }

        /// <summary>The door in words, e.g. "Station 1 Front door".</summary>
        public string Label { get; }

        /// <summary>The output is on: the point is named "...Unlock", so on = the door is unlocked.</summary>
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(StateText))]
        private bool _isUnlocked;

        public string StateText => IsUnlocked ? "Unlocked" : "Locked";
    }

    /// <summary>
    /// The Door Lock tab of the Setting page: one Lock / Unlock pair for each door lock
    /// output of Data\Config.csv (the points whose name has "Dr_Switch": the Station 1 / 2
    /// front and rear doors and the left and right doors).
    /// </summary>
    /// <remarks>
    /// This tab does not hold the machine's manual mode and works in any machine mode: an
    /// output is written straight to the PLC card, as the I/O Diagnostics page does. The PLC
    /// owns the door interlock (its safety circuit still stops the machine when a door opens);
    /// this tab only moves the lock output. The outputs are read while the tab is on screen.
    /// </remarks>
    public partial class DoorLockTabViewModel : SettingsTabBase
    {
        /// <summary>What the door lock points of Config.csv have in common (Stn1_Frnt_Dr_Switch_Unlock, ...).</summary>
        private const string DoorPointMarker = "Dr_Switch";

        private readonly IDigitalIOService _io;
        private readonly IDialogService _dialog;
        private readonly IAppSession _session;
        private readonly IAccessLog _log;
        private IDisposable _following;

        public DoorLockTabViewModel(IDigitalIOService io, IDialogService dialog, IAppSession session, IAccessLog log)
        {
            _io = io;
            _dialog = dialog;
            _session = session;
            _log = log;

            if (_io != null)
            {
                foreach (IOPointSnapshot point in _io.ReadOutputs()
                    .Where(p => p.Name != null && p.Name.IndexOf(DoorPointMarker, StringComparison.OrdinalIgnoreCase) >= 0)
                    .OrderBy(p => p.Bit))
                {
                    Rows.Add(new DoorLockRow(point.Bit, point.Name, point.Address, Describe(point.Name)));
                }
            }

            LockCommand = new AsyncRelayCommand<DoorLockRow>(row => SetAsync(new[] { row }, false), row => !IsBusy && row != null);
            UnlockCommand = new AsyncRelayCommand<DoorLockRow>(row => SetAsync(new[] { row }, true), row => !IsBusy && row != null);
            LockAllCommand = new AsyncRelayCommand(() => SetAsync(Rows.ToList(), false), () => !IsBusy && Rows.Count > 0);
            UnlockAllCommand = new AsyncRelayCommand(() => SetAsync(Rows.ToList(), true), () => !IsBusy && Rows.Count > 0);
        }

        public override string Title => "Door Lock";

        public ObservableCollection<DoorLockRow> Rows { get; } = new ObservableCollection<DoorLockRow>();

        /// <summary>False when Config.csv lists no door lock output: the tab is not offered then.</summary>
        public bool IsPresent => Rows.Count > 0;

        public string Note => "Lock or unlock each door. This works in any machine mode and does not change the mode. "
            + "An output that is on means the door is unlocked.";

        [ObservableProperty]
        [NotifyCanExecuteChangedFor(nameof(LockCommand), nameof(UnlockCommand), nameof(LockAllCommand), nameof(UnlockAllCommand))]
        private bool _isBusy;

        public IAsyncRelayCommand<DoorLockRow> LockCommand { get; }
        public IAsyncRelayCommand<DoorLockRow> UnlockCommand { get; }
        public IAsyncRelayCommand LockAllCommand { get; }
        public IAsyncRelayCommand UnlockAllCommand { get; }

        public override void OnShown()
        {
            if (_io == null || _following != null)
                return;

            _io.IOChanged += OnIoChanged;
            _following = (_io as ILiveStatus)?.FollowStatus();
            Refresh();
        }

        public override void OnHidden()
        {
            if (_io == null || _following == null)
                return;

            _io.IOChanged -= OnIoChanged;
            _following.Dispose();
            _following = null;
        }

        private void OnIoChanged(object sender, EventArgs e)
        {
            OnUi(Refresh);
        }

        private void Refresh()
        {
            IReadOnlyList<IOPointSnapshot> outputs = _io.ReadOutputs();
            foreach (DoorLockRow row in Rows)
            {
                IOPointSnapshot point = outputs.FirstOrDefault(p => p.Bit == row.Bit);
                row.IsUnlocked = point != null && point.IsOn;
            }
        }

        private async Task SetAsync(IList<DoorLockRow> rows, bool unlock)
        {
            if (_io == null || rows.Count == 0 || IsBusy)
                return;

            string what = rows.Count == 1 ? rows[0].Label : "all " + rows.Count + " doors";

            // Unlocking lets a door be opened: ask first. Locking cannot hurt anyone.
            if (unlock && _dialog != null && !_dialog.Confirm("Unlock " + what + "? The door can then be opened by hand.", Title))
                return;

            IsBusy = true;
            try
            {
                var failed = new List<string>();
                foreach (DoorLockRow row in rows)
                {
                    // True only when the PLC held the value written (the card reads it back), so show
                    // it now: the I/O read after a write can still be the one from before it.
                    if (await _io.WriteOutputAsync(row.Name, unlock))
                        row.IsUnlocked = unlock;
                    else
                        failed.Add(row.Label);
                }

                if (_log != null && _session != null)
                    _log.Action(_session.UserName, (int)_session.Level, (unlock ? "unlocked " : "locked ") + what
                        + (failed.Count > 0 ? " (failed: " + string.Join(", ", failed) + ")" : string.Empty));

                if (failed.Count > 0)
                    _dialog?.ShowWarning("Could not " + (unlock ? "unlock " : "lock ") + string.Join(", ", failed)
                        + ". Check that the PLC is connected.", Title);
            }
            finally
            {
                IsBusy = false;
            }
        }

        /// <summary>"Stn1_Frnt_Dr_Switch_Unlock" -&gt; "Station 1 Front door".</summary>
        private static string Describe(string name)
        {
            int marker = name.IndexOf(DoorPointMarker, StringComparison.OrdinalIgnoreCase);
            string door = marker > 0 ? name.Substring(0, marker).Trim('_') : name;

            var words = new List<string>();
            foreach (string part in door.Split(new[] { '_' }, StringSplitOptions.RemoveEmptyEntries))
            {
                switch (part.ToUpperInvariant())
                {
                    case "STN1": words.Add("Station 1"); break;
                    case "STN2": words.Add("Station 2"); break;
                    case "FRNT": words.Add("Front"); break;
                    case "LH": words.Add("Left"); break;
                    case "RH": words.Add("Right"); break;
                    default: words.Add(part); break;
                }
            }

            return words.Count == 0 ? name : string.Join(" ", words) + " door";
        }
    }
}
