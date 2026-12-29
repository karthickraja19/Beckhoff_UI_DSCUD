using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Nova.Abstractions.Machine.Enums;
using Teal.Library.Log;

namespace Nova.Wpf.App.Calibrations
{
    /// <summary>Says which tab this is: CalibrationView.xaml shows StaticDynamicView for it. It holds nothing.</summary>
    public sealed class StaticDynamicTab
    {
        public const string Title = "Static & Dynamic";
        public const string Icon = "Play";
    }

    /// <summary>
    /// The Static &amp; Dynamic tab. Everything is in this file: the buttons' Click methods, the PLC names
    /// and what is written on the screen. No view model, no PlcSymbols.json, no data file (by decision, 2026-12-29).
    ///
    /// The run is the PLC's PROGRAM Static_Dynamic, through GVL_StaticDynamic. The positions and the camera
    /// are the PLC program's own.
    /// </summary>
    public partial class StaticDynamicView : UserControl
    {
        // ------------------------------------------------------------------
        //  PLC names
        // ------------------------------------------------------------------
        private const string PlcMode = "GVL_StaticDynamic.nMode";                   // INT: 1 static, 2 dynamic
        private const string PlcIteration = "GVL_StaticDynamic.nIteration";         // INT: vision commands per run
        private const string PlcStart = "GVL_StaticDynamic.bStart";                 // BOOL, rising edge
        private const string PlcEnd = "GVL_StaticDynamic.bEnd";                     // BOOL, rising edge
        private const string PlcStop = "GVL_StaticDynamic.bStop";                   // BOOL, rising edge
        private const string PlcBusy = "GVL_StaticDynamic.bBusy";                   // BOOL
        private const string PlcDone = "GVL_StaticDynamic.bDone";                   // BOOL
        private const string PlcError = "GVL_StaticDynamic.bError";                 // BOOL
        private const string PlcStep = "GVL_StaticDynamic.nStep";                   // INT
        private const string PlcCount = "GVL_StaticDynamic.nCount";                 // INT: answered OK
        private const string PlcStatus = "GVL_StaticDynamic.sStatus";               // STRING(80)
        private const string PlcReply = "GVL_StaticDynamic.sReply";                 // STRING(80)
        private const string PlcRunMode = "MAIN.runmode.eMode";                     // E_RunMode

        private const short RunModeCalibration = 7;                                 // E_RunMode.CALIBRATION
        private const short ModeStatic = 1;
        private const short ModeDynamic = 2;
        private const int MostIterations = 999;
        private const int PulseMilliseconds = 200;
        private const int StartAnswerMilliseconds = 1500;

        private IDisposable _following;     // not null while the tab is on screen
        private bool _isWorking;            // Start is being sent

        public StaticDynamicView()
        {
            InitializeComponent();

            Loaded += (sender, e) => ShowOrHide();
            Unloaded += (sender, e) => Hidden();
            IsVisibleChanged += (sender, e) => ShowOrHide();
        }


        // ------------------------------------------------------------------
        //  The tab comes on screen / goes off screen
        // ------------------------------------------------------------------

        private void ShowOrHide()
        {
            if (IsLoaded && IsVisible)
                Shown();
            else
                Hidden();
        }

        private void Shown()
        {
            if (_following != null || App.PlcLive == null)
                return;

            App.PlcLive.ValueChanged += PlcValueChanged;
            App.PlcLive.LiveChanged += PlcLiveChanged;
            if (App.Machine != null)
                App.Machine.OnMachineStatusChanged += MachineStatusChanged;

            _following = App.PlcLive.Follow(new Dictionary<string, Type>
            {
                { PlcMode, typeof(short) },
                { PlcIteration, typeof(short) },
                { PlcBusy, typeof(bool) },
                { PlcDone, typeof(bool) },
                { PlcError, typeof(bool) },
                { PlcStep, typeof(short) },
                { PlcCount, typeof(short) },
                { PlcStatus, typeof(PlcString80) },
                { PlcReply, typeof(PlcString80) },
                { PlcRunMode, typeof(short) }
            });

            ShowStatus();
            KeepLooking();
        }

        /// <summary>A run goes on in the PLC when the tab is left.</summary>
        private void Hidden()
        {
            if (_following == null)
                return;

            App.PlcLive.ValueChanged -= PlcValueChanged;
            App.PlcLive.LiveChanged -= PlcLiveChanged;
            if (App.Machine != null)
                App.Machine.OnMachineStatusChanged -= MachineStatusChanged;

            _following.Dispose();
            _following = null;
        }

        /// <summary>
        /// Nothing is reported for a variable the PLC does not have, so the first seconds the tab looks by itself.
        /// </summary>
        private async void KeepLooking()
        {
            for (int i = 0; i < 10 && _following != null; i++)
            {
                await Task.Delay(500);
                if (_following != null)
                    ShowStatus();
            }
        }

        // These three come from other threads: only hand over to the screen's thread.
        private void PlcValueChanged(object sender, string symbol)
        {
            if (symbol != null && (symbol.StartsWith("GVL_StaticDynamic.", StringComparison.OrdinalIgnoreCase)
                || string.Equals(symbol, PlcRunMode, StringComparison.OrdinalIgnoreCase)))
                Dispatcher.BeginInvoke(new Action(ShowStatus));
        }

        private void PlcLiveChanged(object sender, EventArgs e)
        {
            Dispatcher.BeginInvoke(new Action(ShowStatus));
        }

        private void MachineStatusChanged(MachineStatus status)
        {
            Dispatcher.BeginInvoke(new Action(ShowStatus));
        }


        // ------------------------------------------------------------------
        //  Buttons
        // ------------------------------------------------------------------

        private async void StartButton_Click(object sender, RoutedEventArgs e)
        {
            short iteration;
            if (!short.TryParse(IterationBox.Text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out iteration)
                || iteration < 1 || iteration > MostIterations)
            {
                App.Dialog.ShowWarning("The iteration must be a whole number from 1 to " + MostIterations + ".", StaticDynamicTab.Title);
                IterationBox.Focus();
                return;
            }

            bool isDynamic = DynamicRadio.IsChecked == true;
            short mode = isDynamic ? ModeDynamic : ModeStatic;
            string name = isDynamic ? "Dynamic" : "Static";
            if (_isWorking || !App.Dialog.Confirm("Start " + name + " with " + iteration + " vision command(s)?\n\nThe machine will move.",
                StaticDynamicTab.Title))
                return;

            _isWorking = true;
            ShowStatus();
            try
            {
                await Task.Run(() =>
                {
                    App.Plc.WriteSymbol(PlcMode, mode);
                    App.Plc.WriteSymbol(PlcIteration, iteration);
                    Pulse(PlcStart);
                    Logger.WriteLog(LogType.Info, "PLC", "StaticDynamic", name + " started, iteration " + iteration + ".", string.Empty);
                    WaitForStart();
                });
            }
            catch (Exception ex)
            {
                ShowError(ex.Message, ex);
            }
            finally
            {
                _isWorking = false;
                ShowStatus();
            }
        }

        /// <summary>Finish after the vision command now running.</summary>
        private async void EndButton_Click(object sender, RoutedEventArgs e)
        {
            await Send(PlcEnd, "End did not reach the PLC.");
        }

        /// <summary>End the run now.</summary>
        private async void StopButton_Click(object sender, RoutedEventArgs e)
        {
            await Send(PlcStop, "Stop did not reach the PLC. Use the machine's STOP button or the E-stop.");
        }

        private static async Task Send(string symbol, string problem)
        {
            try
            {
                await Task.Run(() => Pulse(symbol));
                Logger.WriteLog(LogType.Info, "PLC", "StaticDynamic", symbol + " sent.", string.Empty);
            }
            catch (Exception ex)
            {
                ShowError(problem + "\n\n" + ex.Message, ex);
            }
        }


        // ------------------------------------------------------------------
        //  What goes to the PLC (on a worker thread)
        // ------------------------------------------------------------------

        private static void Pulse(string symbol)
        {
            App.Plc.WriteSymbol(symbol, true);
            try
            {
                Thread.Sleep(PulseMilliseconds);
            }
            finally
            {
                App.Plc.WriteSymbol(symbol, false);
            }
        }

        /// <summary>The PLC answers Start with busy or with an error. No answer is never taken for a start.</summary>
        private static void WaitForStart()
        {
            DateTime giveUpAt = DateTime.UtcNow.AddMilliseconds(StartAnswerMilliseconds);
            while (!Convert.ToBoolean(App.Plc.ReadSymbol(PlcBusy)))
            {
                if (Convert.ToBoolean(App.Plc.ReadSymbol(PlcError)))
                    throw new InvalidOperationException("The PLC did not run it: " + App.Plc.ReadSymbol(PlcStatus));
                if (DateTime.UtcNow >= giveUpAt)
                    throw new InvalidOperationException("The PLC did not answer Start. Check that the PLC program calls Static_Dynamic.");
                Thread.Sleep(50);
            }
        }

        private static void ShowError(string message, Exception ex)
        {
            Logger.WriteLog(LogType.Error, "PLC", "StaticDynamic", ex.Message, ex.ToString());
            App.Dialog.ShowError(message, StaticDynamicTab.Title);
        }


        // ------------------------------------------------------------------
        //  What is on the screen
        // ------------------------------------------------------------------

        private void ShowStatus()
        {
            if (App.PlcLive == null)
                return;

            bool isBusy;
            bool isLive = App.PlcLive.TryGet(PlcBusy, out isBusy);
            bool isDone = App.PlcLive.Get<bool>(PlcDone);
            bool isError = App.PlcLive.Get<bool>(PlcError);
            bool isAuto = App.Machine != null && App.Machine.IsAutoRunning;
            bool isCalibration = App.PlcLive.Get<short>(PlcRunMode) == RunModeCalibration;

            string colour;
            if (isLive)
            {
                short iteration = App.PlcLive.Get<short>(PlcIteration);
                StatusText.Text = App.PlcLive.Get<PlcString80>(PlcStatus).Text ?? string.Empty;
                ProgressText.Text = App.PlcLive.Get<short>(PlcCount) + " / " + iteration + " vision commands OK"
                    + (isBusy ? "   |   step " + App.PlcLive.Get<short>(PlcStep) : string.Empty);
                ReplyBox.Text = App.PlcLive.Get<PlcString80>(PlcReply).Text ?? string.Empty;
                colour = isError ? "DangerBrush" : isDone ? "SuccessBrush" : "PrimaryBrush";

                // A run started before this tab was opened: show what it runs with.
                if (isBusy && !_isWorking)
                {
                    bool isDynamic = App.PlcLive.Get<short>(PlcMode) == ModeDynamic;
                    DynamicRadio.IsChecked = isDynamic;
                    StaticRadio.IsChecked = !isDynamic;
                    IterationBox.Text = iteration.ToString(CultureInfo.InvariantCulture);
                }
            }
            else
            {
                StatusText.Text = !App.PlcLive.IsLive ? "PLC not connected: " + App.PlcLive.NotLiveReason
                    : App.PlcLive.IsMissing(PlcBusy) ? "The PLC program has no GVL_StaticDynamic: it does not match this HMI."
                    : "Waiting for the PLC";
                ProgressText.Text = string.Empty;
                ReplyBox.Text = string.Empty;
                colour = "DangerBrush";
            }
            StatusText.SetResourceReference(TextBlock.ForegroundProperty, colour);

            AutoHint.Visibility = isLive && !isBusy && !(isAuto && isCalibration) ? Visibility.Visible : Visibility.Collapsed;

            bool isFree = isLive && !isBusy && !_isWorking;
            StartButton.IsEnabled = isFree && isAuto && isCalibration;
            EndButton.IsEnabled = isLive && isBusy;
            StopButton.IsEnabled = isLive && isBusy;
            StaticRadio.IsEnabled = isFree;
            DynamicRadio.IsEnabled = isFree;
            IterationBox.IsEnabled = isFree;
        }
    }

    /// <summary>A PLC STRING(80), 81 bytes with its closing zero.</summary>
    [StructLayout(LayoutKind.Sequential, Pack = 1, CharSet = CharSet.Ansi)]
    public struct PlcString80
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 81)] public string Text;
    }
}
