using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Nova.Abstractions.Hardware;
using Nova.Alarm;
using Nova.Wpf.App.Services.Twincat.HmiDisplay;
using Nova.Wpf.App.Services.Twincat.Mapping;
using Teal.Library.Stepper;

namespace Nova.Wpf.App.Services.Twincat
{
    /// <summary>
    /// Nova <see cref="IStepper"/> over one Beckhoff library I/O stepper, driven from the Stepper
    /// tab. The library gives an I/O stepper Forward, Reverse, Stop and Reset, and its manual
    /// velocity (stepperdata[Id].par.fMvelocity, % of the EL7047's speed range) - the tab's
    /// velocity box.
    /// </summary>
    /// <remarks>
    /// Enable / Disable: FB_StepperSD takes the HMI's jog, stop and reset only while its HMI
    /// enable is latched (hmicmd.benable; hmicmd.bdisable drops it). The library has no command
    /// for these yet, so the adapter writes the two members the
    /// symbol map names (Devices.IoStepper), under the block the library itself gives (its
    /// HmiDisplaySymbol without the trailing "status"). LIBRARY TODO: an IOStepper.Enable() /
    /// Disable(), after which these writes go.
    ///
    /// Status - drive ready, enabled, running, direction and error - is read as an axis's is: while the Stepper tab follows the
    /// stepper (<see cref="FollowStatus"/>), the library reads its current status first
    /// (UpdateIOStepperProperties), then the PLC pushes every change of its HMI display struct
    /// - where the library says it is, read as the struct App.config's IOStepperHmiDisplayType
    /// names - through <see cref="PlcSubscriptions"/>.
    /// </remarks>
    public sealed class TwincatStepperAdapter : IStepper, ILiveStatus, ITwincatStatusSource, ILibraryStatusSource
    {
        private readonly IOStepper _stepper;
        private readonly TwincatPlcConnection _plc;
        private readonly HmiDisplayStatus _display;

        /// <summary>The HMI enable / disable BOOLs' full names; empty when they cannot be named.</summary>
        private readonly string _enableSymbol;
        private readonly string _disableSymbol;

        /// <summary>Why Enable / Disable are not available; null when they are.</summary>
        private readonly string _enableUnavailable;

        /// <summary>Whether this HMI enabled the stepper and has not disabled it since (for the shutdown path).</summary>
        private volatile bool _enabledHere;

        /// <param name="displayType">The struct App.config's IOStepperHmiDisplayType names; null when it names none that fits.</param>
        /// <param name="members">The symbol map's Devices.IoStepper: the enable / disable members of the stepper's block.</param>
        public TwincatStepperAdapter(
            string componentId, IOStepper stepper, TwincatPlcConnection plc, PlcSubscriptions subscriptions, Type displayType,
            IoStepperSymbols members)
        {
            ComponentId = componentId;
            _stepper = stepper ?? throw new ArgumentNullException(nameof(stepper));
            _plc = plc ?? throw new ArgumentNullException(nameof(plc));
            _display = new HmiDisplayStatus(subscriptions, plc, stepper, displayType, stepper.UpdateIOStepperProperties);

            _enableUnavailable = BlockMembers(stepper.HmiDisplaySymbol, members, out _enableSymbol, out _disableSymbol);
        }

        /// <summary>
        /// Names the enable / disable BOOLs from the block the library gives (its status struct is
        /// "{block}.status"); returns why they cannot be named, or null.
        /// </summary>
        private static string BlockMembers(string displaySymbol, IoStepperSymbols members, out string enable, out string disable)
        {
            enable = string.Empty;
            disable = string.Empty;

            if (members == null || !PlcSymbolMap.Has(members.Enable) || !PlcSymbolMap.Has(members.Disable))
                return "The symbol map has no Devices.IoStepper Enable / Disable member for the stepper.";

            const string statusMember = ".status";
            string display = PlcSymbolMap.Of(displaySymbol);
            if (!display.EndsWith(statusMember, StringComparison.OrdinalIgnoreCase))
                return "The library gives no stepper block to enable (status symbol '" + display + "').";

            string block = display.Substring(0, display.Length - statusMember.Length) + ".";
            enable = block + PlcSymbolMap.Of(members.Enable);
            disable = block + PlcSymbolMap.Of(members.Disable);
            return null;
        }

        public event EventHandler LibraryStatusRead
        {
            add { _display.LibraryRead += value; }
            remove { _display.LibraryRead -= value; }
        }

        public IDisposable FollowStatus() => _display.Follow();

        public string ComponentId { get; }

        public IReadOnlyList<string> WatchedSymbols => _display.WatchedSymbols;

        public bool IsAxisBased => false;

        /// <summary>
        /// Latches the PLC's HMI enable: the jog keys are cleared first (a key written while the
        /// stepper was disabled is held by the PLC and would start it the moment it is enabled),
        /// then the disable is released, then the enable is set.
        /// </summary>
        public Task<bool> EnableAsync() => SetEnabled(true);

        /// <summary>Stops the stepper (jog keys cleared), then drops the PLC's HMI enable: enable FALSE, disable held TRUE.</summary>
        public Task<bool> DisableAsync() => SetEnabled(false);

        private Task<bool> SetEnabled(bool enable)
        {
            return Task.Run(() => WriteEnable(enable));
        }

        private bool WriteEnable(bool enable)
        {
            if (_enableUnavailable != null)
            {
                System.Diagnostics.Debug.WriteLine(ComponentId + " enable not available: " + _enableUnavailable);
                return false;
            }

            lock (_plc.SyncRoot)
            {
                try
                {
                    if (!_plc.IsConnected)
                        return false;

                    // Clears hmicmd.bfwd / brev (and holds bstop, which Forward / Reverse release).
                    _stepper.Stop();

                    if (enable)
                    {
                        _plc.WriteSymbol(_disableSymbol, false);
                        _plc.WriteSymbol(_enableSymbol, true);
                    }
                    else
                    {
                        _plc.WriteSymbol(_enableSymbol, false);
                        _plc.WriteSymbol(_disableSymbol, true);
                    }

                    _enabledHere = enable;
                    return true;
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine(ComponentId + (enable ? " enable" : " disable") + " failed: " + ex.Message);
                    return false;
                }
            }
        }

        /// <summary>Why the Enable switch cannot work for this stepper; null when it can.</summary>
        public string EnableUnavailableReason => _enableUnavailable;

        /// <summary>The PLC's manual velocity is % of the EL7047's speed range.</summary>
        public double MaxSpeed => IOStepper.MaxVelocity;

        /// <summary>Reads the PLC's manual velocity (par.fMvelocity) once, through the library.</summary>
        public Task<double?> ReadSpeedAsync()
        {
            return Task.Run(() =>
            {
                lock (_plc.SyncRoot)
                {
                    try
                    {
                        if (!_plc.IsConnected)
                            return (double?)null;

                        _stepper.UpdateIOStepperProperties();
                        double velocity = _stepper.ManualVelocity;
                        return double.IsNaN(velocity) ? (double?)null : velocity;
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine(ComponentId + " velocity read failed: " + ex.Message);
                        return null;
                    }
                }
            });
        }

        /// <summary>
        /// Runs forward; a <paramref name="speed"/> &gt; 0 is first written as the PLC's manual
        /// velocity (% of the drive's range), which the PLC jogs with in MANUAL.
        /// </summary>
        public Task<bool> ForwardAsync(double speed) => RunWithSpeed(speed, _stepper.Forward);

        /// <summary>Runs in reverse; <paramref name="speed"/> as for <see cref="ForwardAsync"/>.</summary>
        public Task<bool> ReverseAsync(double speed) => RunWithSpeed(speed, _stepper.Reverse);

        public Task<bool> StopAsync() => RunLocked(_stepper.Stop);

        public Task ResetAlarmAsync() => RunLocked(_stepper.Reset);

        /// <summary>
        /// Stop sent from the shutdown path, so a manual move started here does not outlive the HMI;
        /// a stepper this HMI enabled is disabled too (the PLC keeps its HMI enable latched in every
        /// mode, and an auto sequence's disable waits for status.benable to drop).
        /// </summary>
        public void StopOnExit()
        {
            try
            {
                if (_enabledHere)
                {
                    WriteEnable(false);
                    return;
                }

                lock (_plc.SyncRoot)
                {
                    if (_plc.IsConnected)
                        _stepper.Stop();
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(ComponentId + " stop on exit failed: " + ex.Message);
            }
        }

        /// <summary>
        /// Running and error as the PLC last pushed them - or, until it pushes them, as the
        /// library read them when the stepper was followed. Never touches the PLC, so it is
        /// safe on any thread; with neither it says why instead of showing old values as current.
        /// </summary>
        public AxisStatusSnapshot ReadStatus()
        {
            var snapshot = new AxisStatusSnapshot { ComponentId = ComponentId };

            IAxisHmiDisplay display;
            string reason;
            if (_display.TryRead(out display, out reason))
            {
                display.Fill(snapshot);
            }
            else if (_display.HasLibraryStatus)
            {
                snapshot.IsInError = _stepper.Error;
                snapshot.IsMoving = _stepper.Running;
                snapshot.State = _stepper.Error ? "Error" : (_stepper.Running ? "Running" : "Ready");
            }
            else
            {
                snapshot.State = reason;
            }

            return snapshot;
        }

        /// <summary>Sets the velocity (when one is given) and starts the run, under one PLC lock; a velocity not taken does not start it.</summary>
        private Task<bool> RunWithSpeed(double speed, Action run)
        {
            return Task.Run(() =>
            {
                lock (_plc.SyncRoot)
                {
                    try
                    {
                        if (!_plc.IsConnected)
                            return false;

                        if (speed > 0 && !_stepper.SetManualVelocity(speed))
                            return false;

                        run();
                        return true;
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine(ComponentId + " command failed: " + ex.Message);
                        return false;
                    }
                }
            });
        }

        /// <summary>The library's commands are void and log their own failures, so a command that did not take shows in the log.</summary>
        private Task<bool> RunLocked(Action action)
        {
            return Task.Run(() =>
            {
                lock (_plc.SyncRoot)
                {
                    try
                    {
                        if (!_plc.IsConnected)
                            return false;

                        action();
                        return true;
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine(ComponentId + " command failed: " + ex.Message);
                        return false;
                    }
                }
            });
        }
    }
}
