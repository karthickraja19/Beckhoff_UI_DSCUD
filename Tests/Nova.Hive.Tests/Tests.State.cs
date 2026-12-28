using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Controls;
using Newtonsoft.Json.Linq;
using Nova.Abstractions.Services;

namespace Nova.Hive.Tests
{
    /// <summary>Sections 1, 2 and 6 of Docs\HIVE_Test_Cases.md.</summary>
    internal static partial class Tests
    {
        private static bool HasErrorKeys(JObject payload)
        {
            return payload["data"]["code"] != null || payload["data"]["error_message"] != null || payload["data"]["error_detail"] != null;
        }

        private static void IsState(Result t, JObject payload, int state, int previous, string code)
        {
            t.Equal(state, payload["machine_state"], "machine_state");
            t.Equal(previous, payload["data"]["previous_state"], "previous_state");
            if (code != null) t.Equal(code, payload["data"]["code"], "code");
            else t.Check(!HasErrorKeys(payload), "no error keys on state " + state, payload["data"]);
        }

        [Case("ST-01", "Idle, a unit enters: Running")]
        public static void St01(Rig rig, Result t)
        {
            rig.Hive.UnitEntered();
            JObject p = rig.Last();
            IsState(t, p, 1, 2, null);
            t.Check(p["data"]["u_id"] == null, "no u_id on an automatic change", p["data"]["u_id"]);
        }

        [Case("ST-02", "No unit for 90 s: Idle")]
        public static void St02(Rig rig, Result t)
        {
            DateTime t0 = DateTime.Now;
            var machine = new HiveStateMachine(HiveStateMachine.Idle, t0) { FollowsUnits = true };
            machine.MachineStateChanged(PlcMachineState.AutoRunning, t0);
            machine.UnitEntered(t0);
            machine.CheckIdle(t0.AddSeconds(89));
            t.Equal(1, machine.CurrentState, "state 89 s after the last unit");
            machine.CheckIdle(t0.AddSeconds(91));
            t.Equal(2, machine.CurrentState, "state 91 s after the last unit");
            machine.CheckIdle(t0.AddHours(1));
            t.Equal(2, machine.CurrentState, "state 1 hour after the last unit");
        }

        [Case("ST-03", "Pause while Running: stays Running until 90 s")]
        public static void St03(Rig rig, Result t)
        {
            rig.Running();
            rig.Plc(PlcMachineState.Pause);
            t.Equal(1, rig.Hive.CurrentState, "state right after Pause");
        }

        [Case("ST-04", "Start pressed while Idle, no unit yet: stays Idle")]
        public static void St04(Rig rig, Result t)
        {
            rig.Plc(PlcMachineState.AutoRunning);
            t.Equal(2, rig.Hive.CurrentState, "state after Start without a unit");
        }

        [Case("ST-05", "Stopping alarm while Running: Downtime with its code")]
        public static void St05(Rig rig, Result t)
        {
            rig.Running();
            rig.AlarmOn("E1");
            JObject p = rig.Last();
            IsState(t, p, 5, 1, "M03CVSO-01");
            t.Equal("Motion Error", p["data"]["error_message"], "error_message");
            t.Equal("Conveyor stopper1 back timeout", p["data"]["error_detail"], "error_detail");
        }

        [Case("ST-06", "Second alarm while down: no second payload")]
        public static void St06(Rig rig, Result t)
        {
            rig.Running();
            rig.AlarmOn("E1");
            int before = rig.States().Count;
            rig.AlarmOn("E2");
            t.Equal(before, rig.States().Count, "number of machine_state payloads");
        }

        [Case("ST-07", "Reset and Start do not leave Downtime")]
        public static void St07(Rig rig, Result t)
        {
            rig.Running();
            rig.AlarmOn("E1");
            rig.Plc(PlcMachineState.Alarm);
            int before = rig.States().Count;
            rig.AlarmsOff();
            rig.Plc(PlcMachineState.Idle);
            rig.Plc(PlcMachineState.AutoRunning);
            rig.Hive.UnitEntered();
            t.Equal(5, rig.Hive.CurrentState, "state");
            t.Equal(before, rig.States().Count, "number of machine_state payloads");
        }

        [Case("ST-08", "Machine stops without an alarm: Downtime")]
        public static void St08(Rig rig, Result t)
        {
            rig.Running();
            rig.Plc(PlcMachineState.Stop);
            t.Check(Ui.Until(() => rig.Hive.CurrentState == 5, 6000), "Downtime within 6 s", rig.Hive.CurrentState);
            JObject p = rig.Last();
            IsState(t, p, 5, 1, "O99OOOO-01");
            t.Equal("Others", p["data"]["error_message"], "error_message");
        }

        [Case("ST-09", "GUI Stop: badge first, then Downtime")]
        public static void St09(Rig rig, Result t)
        {
            rig.Running();
            Ui.Post(rig.Prompt.RecordStopDowntime);
            Ui.Wait<OperatorDialog>();
            t.Equal(1, rig.Hive.CurrentState, "state while the badge dialog is open");
            Rig.Swipe(Rig.Badge1);
            JObject p = rig.Last();
            IsState(t, p, 5, 1, "O99OOOO-01");
            t.Check(p["data"]["u_id"] != null, "u_id is sent");
        }

        [Case("ST-10", "GUI Stop, badge cancelled")]
        public static void St10(Rig rig, Result t)
        {
            rig.Running();
            int before = rig.States().Count;
            Ui.Post(rig.Prompt.RecordStopDowntime);
            Ui.Cancel(Ui.Wait<OperatorDialog>());
            t.Equal(1, rig.Hive.CurrentState, "state");
            t.Equal(before, rig.States().Count, "number of machine_state payloads");
        }

        [Case("ST-11", "GUI Stop while down: nothing")]
        public static void St11(Rig rig, Result t)
        {
            rig.Running();
            rig.AlarmOn("E1");
            int before = rig.States().Count;
            Ui.Do(rig.Prompt.RecordStopDowntime);
            t.Equal(0, Ui.Open<OperatorDialog>().Count, "number of badge dialogs");
            t.Equal(before, rig.States().Count, "number of machine_state payloads");
        }

        [Case("ST-12", "Payload keys, types and time format")]
        public static void St12(Rig rig, Result t)
        {
            rig.Enter("PD-01");
            string raw = rig.Gateway.Of("machinestate").Count > 0 ? null : "";
            rig.Flush();
            raw = rig.Gateway.Of("machinestate").First(r => (int)r.Body["data"]["sequence"] == 0).Json;
            JObject p = rig.Last();
            t.Equal(JTokenType.Integer, p["machine_state"].Type, "type of machine_state");
            foreach (string key in new[] { "machine_type", "sw_version", "code", "error_message", "error_detail", "MS_SHA1" })
                t.Check(p["data"][key] != null && p["data"][key].Type == JTokenType.String && ((string)p["data"][key]).Length > 0, key + " is a filled string", p["data"][key]);
            foreach (string key in new[] { "previous_state", "sequence" })
                t.Check(p["data"][key] != null && p["data"][key].Type == JTokenType.Integer, key + " is an integer", p["data"][key]);
            t.Equal("all running", p["data"]["degraded_status"], "degraded_status");
            t.Check(Regex.IsMatch(raw, "\"state_change_time\":\"\\d{4}-\\d\\d-\\d\\dT\\d\\d:\\d\\d:\\d\\d\\.\\d{3}[+-]\\d{4}\""), "state_change_time as YYYY-mm-ddTHH:MM:ss.SSS+hhmm", raw);
            t.Seen.Add(raw);
        }

        [Case("ST-13", "u_id of a manual change")]
        public static void St13(Rig rig, Result t)
        {
            rig.Enter("PD-01");
            string id = (string)rig.Last()["data"]["u_id"];
            t.Check(id != null, "u_id is sent");
            if (id == Rig.Badge2) return;
            t.Check(id == "2", "u_id is the badge (v5.4) or the level (v5.6)", id);
            t.Changed.Add("u_id is the operator's level (" + id + "), not the badge number: v5.6 changed it");
        }

        [Case("ST-14", "Downtime to Running by hand")]
        public static void St14(Rig rig, Result t)
        {
            rig.Running();
            rig.AlarmOn("E1");
            rig.AlarmsOff();
            Ui.Click(rig.OpenChip(), "RunningButton");
            OperatorDialog badge = Ui.Wait<OperatorDialog>();
            var box = (TextBox)Ui.Get(() => Ui.Named(badge, "OperatorBox"));
            Ui.Scan(box, Rig.Badge1);
            t.Check(!Ui.Enabled(badge, "OkButton"), "a Level 1 badge is refused");
            Rig.Swipe();
            IsState(t, rig.Last(), 1, 5, null);
        }

        [Case("ST-15", "Running by hand while the alarm still stands")]
        public static void St15(Rig rig, Result t)
        {
            rig.Running();
            rig.AlarmOn("E1");
            rig.Plc(PlcMachineState.Alarm);
            HiveStateDialog states = rig.OpenChip();
            if (!Ui.Enabled(states, "RunningButton")) { t.Check(true, ""); return; }
            Ui.Click(states, "RunningButton");
            Rig.Swipe();
            Thread.Sleep(6000);   // longer than the 3 s the application waits for an alarm
            t.Equal(5, rig.Hive.CurrentState, "state 6 s after changing to Running with the alarm still on");
        }

        [Case("ST-16", "Hash key file cannot be read: Downtime")]
        public static void St16(Rig rig, Result t)
        {
            rig.Enter("PD-01");
            rig.KeyFiles[1].Value = null;
            rig.KeyFiles[1].Error = "file not found";
            rig.GoRunning();
            t.Check(Ui.Until(() => rig.Hive.CurrentState == 5, 3000), "back in Downtime", rig.Hive.CurrentState);
            JObject p = rig.Last();
            IsState(t, p, 5, 1, "O99OOOO-01");
            t.Check(((string)p["data"]["error_detail"] ?? "").Contains("CD_SHA1"), "error_detail names CD_SHA1", p["data"]["error_detail"]);
            t.Check(rig.Hive.HmiStopRequested, "the PLC is asked to stop");
        }

        [Case("ST-17", "Gateway down: payload kept and sent after a restart")]
        public static void St17(Rig rig, Result t)
        {
            rig.Running();
            rig.Gateway.StateStatus = 503;
            rig.Enter("PD-01");
            rig.Flush();
            rig.Gateway.StateStatus = 200;
            int before = rig.Gateway.Of("machinestate").Count(r => (string)r.Body["data"]["code"] == "PD-01");
            rig.Restart();
            t.Equal(5, rig.Hive.CurrentState, "state after the restart");
            rig.Flush();
            t.Check(rig.Gateway.Of("machinestate").Count(r => (string)r.Body["data"]["code"] == "PD-01") > before, "PD-01 is sent again after the restart");
        }

        // ---------- 2. unplanned and manual ----------

        [Case("UD-01", "Unplanned to planned is prohibited")]
        public static void Ud01(Rig rig, Result t)
        {
            rig.Running();
            rig.AlarmOn("E1");
            HiveStateDialog states = rig.OpenChip();
            t.Check(!Ui.Enabled(states, "PlannedButton"), "Planned downtime is disabled");
            t.Seen.Add(Ui.Text(states, "PlannedNote"));
            Ui.Cancel(states);
            foreach (PlannedDowntimeReason reason in PlannedDowntimeReason.All)
            {
                string refused = rig.Hive.ChangeStateManually(5, Rig.Badge3, reason.ToError("x"), 3);
                t.Check(refused != null, reason.Code + " is refused");
            }
            t.Equal("M03CVSO-01", rig.Hive.RootError.Code, "code");
        }

        [Case("UD-02", "10 debug units under an unplanned code")]
        public static void Ud02(Rig rig, Result t)
        {
            rig.Running();
            rig.AlarmOn("E1");
            for (int i = 1; i <= 9; i++) rig.Hive.UnitProcessed("U" + i);
            Ui.Settle(300);
            t.Check(Ui.MessageText() == null, "no message after 9 units", Ui.MessageText());
            rig.Hive.UnitProcessed("U10");
            string text = Ui.CloseMessage();
            t.Check(text.Contains("10"), "message at the 10th unit", text);
        }

        [Case("UD-03", "Manual downtime by selection only")]
        public static void Ud03(Rig rig, Result t)
        {
            rig.Running();
            Ui.Click(rig.OpenChip(), "ManualButton");
            ManualDowntimeDialog dialog = Ui.Wait<ManualDowntimeDialog>();
            for (int step = 0; step < 4; step++) Ui.Click(dialog, "OkButton");
            t.Check(Ui.Get(() => ((TextBox)Ui.Named(dialog, "GeneratedCodeBox")).IsReadOnly), "the code cannot be typed");
            Ui.Click(dialog, "OkButton");
            t.Equal(1, rig.Hive.CurrentState, "state before the badge");
            Rig.Swipe();
            JObject p = rig.Last();
            string code = (string)p["data"]["code"];
            IsState(t, p, 5, 1, code);
            t.Check(Regex.IsMatch(code ?? "", @"^[A-Z]\d\d[A-Z0-9]{2}[A-Z0-9]{2}-\d\d(-\d\d)?$"), "code by the formula of p.30", code);
            t.Seen.Add(code + " / " + p["data"]["error_message"] + " / " + p["data"]["error_detail"]);
        }

        [Case("UD-04", "Alarm pop-up confirmed with a repair action")]
        public static void Ud04(Rig rig, Result t)
        {
            rig.WithPopup();
            rig.Running();
            rig.AlarmOn("E1");
            AlarmPopup popup = Ui.Wait<AlarmPopup>();
            Ui.Do(() =>
            {
                ((ComboBox)Ui.Named(popup, "RepairActionBox")).SelectedIndex = 9;
                ((TextBox)Ui.Named(popup, "ChangeDetailBox")).Text = "Stopper sensor loose";
            });
            Ui.Click(popup, "ConfirmButton");
            Rig.Swipe();
            Ui.WaitClosed(popup);
            JObject p = rig.Last();
            IsState(t, p, 5, 5, "M03CVSO-01-09");
            t.Equal("Stopper sensor loose", p["data"]["error_detail"], "error_detail");
            t.Check(p["data"]["u_id"] != null, "u_id is sent");
        }

        [Case("UD-05", "Alarm pop-up stays until a badge is read")]
        public static void Ud05(Rig rig, Result t)
        {
            rig.WithPopup();
            rig.Running();
            rig.AlarmOn("E1");
            AlarmPopup popup = Ui.Wait<AlarmPopup>();
            int before = rig.States().Count;
            Ui.Click(popup, "ConfirmButton");
            Ui.Cancel(Ui.Wait<OperatorDialog>());
            t.Check(Ui.Get(() => popup.IsVisible), "the pop-up is still open");
            t.Equal(before, rig.States().Count, "number of machine_state payloads");
        }

        [Case("UD-06", "Confirming an alarm that does not stop the machine")]
        public static void Ud06(Rig rig, Result t)
        {
            rig.WithPopup();
            rig.Running();
            rig.AlarmOn("W1");
            t.Equal(1, rig.Hive.CurrentState, "state after the warning");
            AlarmPopup popup = Ui.Wait<AlarmPopup>();
            Ui.Click(popup, "ConfirmButton");
            Rig.Swipe();
            t.Equal(1, rig.Hive.CurrentState, "state after confirming the warning");
        }

        // ---------- 6. machine data and sequences ----------

        [Case("MD-01", "Unit not confirmed by the gateway")]
        public static void Md01(Rig rig, Result t)
        {
            rig.Running();
            rig.Gateway.UnitStatus = 500;
            rig.Hive.SendUnit(rig.Unit("SN00000001"));
            t.Check(Ui.Until(() => rig.Hive.CurrentState == 5, 10000), "Downtime", rig.Hive.CurrentState);
            t.Equal(3, rig.Gateway.Of("machinedata").Count, "number of attempts");
            IsState(t, rig.Last(), 5, 1, "X03IPOO-01");
            t.Check(rig.Hive.HmiStopRequested, "the PLC is asked to stop");
        }

        [Case("MD-04", "Gateway does not answer a unit")]
        public static void Md04(Rig rig, Result t)
        {
            rig.Running();
            rig.Gateway.UnitDelay = 8000;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            rig.Hive.SendUnit(rig.Unit("SN00000001"));
            t.Check(Ui.Until(() => rig.Hive.CurrentState == 5, 15000), "Downtime", rig.Hive.CurrentState);
            if (clock.Elapsed.TotalSeconds > 3.5)
                t.Questions.Add("Downtime " + clock.Elapsed.TotalSeconds.ToString("0.0") + " s after the payload is sent (3 tries of 2 s, after S12). DFM p.14 allows 3 s");
        }

        [Case("MD-02", "Planned downtime goes to every sequence")]
        public static void Md02(Rig rig, Result t)
        {
            rig.Running();
            rig.Enter("PD-01");
            foreach (int sequence in new[] { 0, 10, 21, 22 })
            {
                JObject p = rig.States(sequence).LastOrDefault();
                t.Check(p != null, "sequence " + sequence + " is reported");
                if (p != null) IsState(t, p, 5, 1, "PD-01");
            }
            t.Equal("all running", rig.Last()["data"]["degraded_status"], "degraded_status");
        }

        [Case("MD-03", "Alarm on one dispensing gantry")]
        public static void Md03(Rig rig, Result t)
        {
            rig.Running();
            rig.AlarmOn("E1", 1, 11);
            IsState(t, rig.Last(), 5, 1, "M03CVSO-01");
            IsState(t, rig.States(21).Last(), 5, 1, "M03CVSO-01");
            t.Equal(1, rig.States(22).Last()["machine_state"], "state of the other gantry (22)");
        }
    }
}
