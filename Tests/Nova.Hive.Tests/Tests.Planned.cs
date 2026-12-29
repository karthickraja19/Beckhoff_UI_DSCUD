using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using Newtonsoft.Json.Linq;
using Nova.Abstractions.Data;
using Nova.Abstractions.Services;
using Nova.Wpf.App.Services;

namespace Nova.Hive.Tests
{
    /// <summary>Sections 3 to 5 of Docs\HIVE_Test_Cases.md: planned downtime, through the real dialogs.</summary>
    internal static partial class Tests
    {
        /// <summary>DFM v5.4 p.31, the planned downtime table. True = marked "*" (PD-17 may follow).</summary>
        private static readonly Dictionary<string, KeyValuePair<string, bool>> V54 = new Dictionary<string, KeyValuePair<string, bool>>
        {
            { "PD-01", Row("Daily Maintenance", false) }, { "PD-02", Row("Glue Change", true) }, { "PD-03", Row("Needle Change", true) },
            { "PD-04", Row("Valve Change", true) }, { "PD-05", Row("Stress Test", false) }, { "PD-06", Row("Laser Calibration", true) },
            { "PD-07", Row("Consumable Part Replacement", true) }, { "PD-08", Row("Material Replacement", false) },
            { "PD-09", Row("Weekly Maintenance", false) }, { "PD-10", Row("Glue Weighing", true) }, { "PD-11", Row("LAD", false) },
            { "PD-12", Row("Nozzle Change", true) }, { "PD-13", Row("CCD Repeatability Testing", false) },
            { "PD-14", Row("Dispensing Pose Calibration", true) }, { "PD-15", Row("Hash Key Mismatch", false) },
            { "PD-16", Row("24hr Dry Run", false) }, { "PD-17", Row("Tuning/Debug Material Run", false) },
            { "PD-99", Row("Other", false) }, { "PD-100", Row("Offline Processing", false) },
        };

        /// <summary>Names v5.6 p.38 gives instead.</summary>
        private static readonly Dictionary<string, string> V56Names = new Dictionary<string, string> { { "PD-01", "Maintenance" }, { "PD-16", "Dry Run" } };

        private static KeyValuePair<string, bool> Row(string name, bool star) { return new KeyValuePair<string, bool>(name, star); }

        private static void NameIs(Result t, string code, string found, string what)
        {
            string v56;
            if (found == V54[code].Key) { t.Check(true, ""); return; }
            if (V56Names.TryGetValue(code, out v56) && found == v56) { t.Changed.Add(what + " of " + code + " is \"" + found + "\" (v5.4: \"" + V54[code].Key + "\")"); return; }
            t.Check(false, what + " of " + code + " is \"" + V54[code].Key + "\"", found);
        }

        private static TextBox BadgeBox(OperatorDialog dialog) { return (TextBox)Ui.Get(() => Ui.Named(dialog, "OperatorBox")); }

        // ---------- 3. rules for every code ----------

        [Case("PD-A01", "The list has every code of the table")]
        public static void A01(Rig rig, Result t)
        {
            rig.Running();
            PlannedDowntimeDialog list = rig.OpenPlanned();
            Dictionary<string, string> options = Rig.Options(list);
            foreach (string code in V54.Keys)
            {
                if (options.ContainsKey(code)) NameIs(t, code, PlannedDowntimeReason.Find(code).Name, "name");
                else if (code == "PD-09") t.Changed.Add("PD-09 Weekly Maintenance is not in the list: v5.6 merged it into PD-01");
                else t.Check(false, code + " is in the list");
            }
            string extra = string.Join(", ", options.Keys.Where(c => !V54.ContainsKey(c)));
            if (extra.Length > 0) t.Changed.Add("also offered: " + extra + " (added in v5.6)");
        }

        [Case("PD-A02", "Codes are chosen, never typed")]
        public static void A02(Rig rig, Result t)
        {
            rig.Running();
            PlannedDowntimeDialog list = rig.OpenPlanned();
            t.Check(!Ui.Enabled(list, "OkButton"), "OK is disabled before a code is chosen");
            int boxes = Ui.Get(() => Ui.All<TextBox>(list).Count(b => b.IsVisible));
            t.Equal(0, boxes, "number of text fields shown");
            Rig.Select(list, "PD-01");
            t.Check(Ui.Enabled(list, "OkButton"), "OK is enabled after a code is chosen");
        }

        [Case("PD-A03", "Cancel at every step changes nothing")]
        public static void A03(Rig rig, Result t)
        {
            rig.Running();
            int before = rig.States().Count;
            Ui.Cancel(rig.OpenChip());
            t.Equal(1, rig.Hive.CurrentState, "state after Cancel at the state dialog");
            PlannedDowntimeDialog list = rig.OpenPlanned();
            Rig.Select(list, "PD-03");
            Ui.Cancel(list);
            t.Equal(1, rig.Hive.CurrentState, "state after Cancel at the list");
            rig.Choose("PD-03");
            OperatorDialog badge = Ui.Wait<OperatorDialog>();
            Ui.Scan(BadgeBox(badge), Rig.Badge2);
            Ui.Cancel(badge);
            t.Equal(1, rig.Hive.CurrentState, "state after Cancel at the badge");
            t.Equal(before, rig.States().Count, "number of machine_state payloads");
        }

        [Case("PD-A04", "Level 1 refused, Level 2 accepted")]
        public static void A04(Rig rig, Result t)
        {
            rig.Running();
            rig.Choose("PD-03");
            OperatorDialog badge = Ui.Wait<OperatorDialog>();
            t.Check(!Ui.Enabled(badge, "OkButton"), "OK is disabled before a badge");
            Ui.Scan(BadgeBox(badge), Rig.Badge1);
            t.Check(!Ui.Enabled(badge, "OkButton"), "OK stays disabled for Level 1");
            t.Check(Ui.Text(badge, "MessageText").Contains("Level 2"), "the reason is shown", Ui.Text(badge, "MessageText"));
            Rig.Swipe();
            IsState(t, rig.Last(), 5, 1, "PD-03");
        }

        [Case("PD-A05", "A typed badge number is refused")]
        public static void A05(Rig rig, Result t)
        {
            rig.Running();
            rig.Choose("PD-03");
            OperatorDialog badge = Ui.Wait<OperatorDialog>();
            Ui.TypeByHand(BadgeBox(badge), Rig.Badge2);
            t.Check(!Ui.Enabled(badge, "OkButton"), "OK is disabled");
            t.Equal("", Ui.Text(badge, "OperatorBox"), "text in the box");
            t.Seen.Add(Ui.Text(badge, "MessageText"));
        }

        [Case("PD-A06", "Badge of the wrong length, unknown badge")]
        public static void A06(Rig rig, Result t)
        {
            rig.Running();
            rig.Choose("PD-03");
            OperatorDialog badge = Ui.Wait<OperatorDialog>();
            Ui.Scan(BadgeBox(badge), "12");
            t.Check(!Ui.Enabled(badge, "OkButton"), "OK is disabled for 2 characters");
            Ui.Scan(BadgeBox(badge), "9999999999");
            t.Check(!Ui.Enabled(badge, "OkButton"), "OK is disabled for an unknown badge");
        }

        [Case("PD-A07", "PD-99 and PD-100 need details")]
        public static void A07(Rig rig, Result t)
        {
            rig.Running();
            foreach (string code in new[] { "PD-99", "PD-100" })
            {
                PlannedDowntimeDialog list = rig.OpenPlanned();
                Rig.Select(list, code);
                t.Check(!Ui.Enabled(list, "OkButton"), code + ": OK is disabled without details");
                Rig.Select(list, code, "   ");
                t.Check(!Ui.Enabled(list, "OkButton"), code + ": OK is disabled for blanks");
                Ui.Cancel(list);
            }
            rig.Enter("PD-99", "Move the exhaust pipe");
            t.Equal("Move the exhaust pipe", rig.Last()["data"]["error_detail"], "error_detail");
        }

        [Case("PD-A08", "PD-05 only without MES")]
        public static void A08(Rig rig, Result t)
        {
            rig.Running();
            PlannedDowntimeDialog list = rig.OpenPlanned();
            t.Check(Rig.Options(list)["PD-05"] != null, "PD-05 is disabled with MES");
            Ui.Cancel(list);
            rig.Mes.IsConfigured = false;
            list = rig.OpenPlanned();
            t.Check(Rig.Options(list)["PD-05"] == null, "PD-05 is enabled without MES", Rig.Options(list)["PD-05"]);
        }

        [Case("PD-A09", "The same code again is not possible")]
        public static void A09(Rig rig, Result t)
        {
            rig.Enter("PD-03");
            t.Check(Rig.Options(rig.OpenPlanned())["PD-03"] != null, "PD-03 is disabled while in PD-03");
        }

        [Case("PD-A10", "One planned code to another")]
        public static void A10(Rig rig, Result t)
        {
            rig.Enter("PD-01");
            rig.Enter("PD-03");
            IsState(t, rig.Last(), 5, 5, "PD-03");
        }

        [Case("PD-A11", "Alarm during planned downtime: no second payload")]
        public static void A11(Rig rig, Result t)
        {
            rig.Enter("PD-03");
            int before = rig.States().Count;
            rig.AlarmOn("E1");
            t.Equal(before, rig.States().Count, "number of machine_state payloads");
            t.Equal("PD-03", rig.Hive.RootError.Code, "code");
        }

        [Case("PD-A12", "Alarm pop-up confirmed during planned downtime")]
        public static void A12(Rig rig, Result t)
        {
            rig.WithPopup();
            rig.Enter("PD-03");
            rig.AlarmOn("E1");
            AlarmPopup popup = Ui.Wait<AlarmPopup>();
            Ui.Click(popup, "ConfirmButton");
            Rig.Swipe();
            Ui.WaitClosed(popup);
            JObject p = rig.Last();
            t.Equal(5, p["machine_state"], "machine_state");
            t.Check(p["data"]["code"] != null, "a code is sent");
            HiveStateDialog states = rig.OpenChip();
            if ((string)p["data"]["code"] != "PD-03")
                t.Questions.Add("the downtime changes from PD-03 to " + p["data"]["code"] + "; Planned downtime is then "
                    + (Ui.Enabled(states, "PlannedButton") ? "still possible" : "disabled, so the needle change goes on as unplanned downtime and PD-17 cannot follow"));
        }

        [Case("PD-A13", "Planned downtime to Running")]
        public static void A13(Rig rig, Result t)
        {
            rig.Enter("PD-03");
            rig.GoRunning();
            IsState(t, rig.Last(), 1, 5, null);
        }

        [Case("PD-A14", "HMI restarted during PD-02")]
        public static void A14(Rig rig, Result t)
        {
            rig.Running();
            rig.EnterGlue();
            rig.Flush();
            rig.Restart();
            t.Equal(5, rig.Hive.CurrentState, "state after the restart");
            HiveStateDialog states = rig.OpenChip();
            t.Seen.Add("the dialog says: " + Ui.Text(states, "CurrentStateText"));
            t.Check(Ui.Text(states, "CurrentStateText").Contains("PD-02"), "the dialog still names PD-02", Ui.Text(states, "CurrentStateText"));
            t.Check(Ui.Enabled(states, "PlannedButton"), "Planned downtime (PD-17) can be chosen", "disabled: " + Ui.Text(states, "PlannedNote"));
        }

        [Case("PD-A15", "Alarm while the PD-02 dialog is open")]
        public static void A15(Rig rig, Result t)
        {
            rig.SetGantry("Front", g => g.GlueSn = "OLDGLUE000001");
            rig.Running();
            ProcedureDialog dialog = rig.OpenGlue(Rig.Badge2, "NEWGLUE000001");
            rig.AlarmOn("E1");
            Ui.Click(dialog, "OkButton");
            string message = Ui.CloseMessage();
            t.Check(message.Contains("not changed"), "the operator is told", message);
            t.Equal("M03CVSO-01", rig.Hive.RootError.Code, "code");
            if (rig.Gantry("Front").GlueSn != "OLDGLUE000001")
                t.Questions.Add("HIVE refuses PD-02 but the new glue SN is recorded all the same. The specification does not say whether to keep it: the cartridge may really have been changed");
        }

        [Case("PD-A16", "Planned downtime reported to MES")]
        public static void A16(Rig rig, Result t)
        {
            var reporter = rig.Add(new MesStateReporter(rig.Hive, rig.Mes, () => "BE010", () => "TEAL", () => "C1"));
            reporter.Start();
            rig.Enter("PD-03");
            rig.GoRunning();
            Ui.Until(() => rig.Mes.States.Count >= 2, 3000);
            t.Equal(2, rig.Mes.States.Count, "number of MES reports");
            JObject down = JObject.Parse(rig.Mes.States[0]), up = JObject.Parse(rig.Mes.States[1]);
            t.Equal("5", down["machine_State"], "machine_State"); t.Equal("PD-03", down["code"], "code");
            t.Equal("Needle Change", down["message"], "message"); t.Equal(Rig.Badge2, down["uid"], "uid");
            t.Equal("", down["resolved_Time"], "resolved_Time while down");
            t.Equal("1", up["machine_State"], "machine_State"); t.Equal("PD-03", up["code"], "code on 5 to 1");
            t.Equal(down["occurrence_Time"], up["occurrence_Time"], "occurrence_Time on 5 to 1");
            t.Check(((string)up["resolved_Time"]).Length > 0, "resolved_Time is filled on 5 to 1");
        }

        [Case("PD-A17", "HMI restarted during PD-17: limit of 5 units")]
        public static void A17(Rig rig, Result t)
        {
            rig.Enter("PD-03");
            rig.Enter("PD-17");
            Units(rig, 2);
            rig.Flush();
            rig.Restart();
            Units(rig, 5);
            t.Check(Ui.MessageText() != null, "the pop-up of the 5 unit limit is shown", "no message after 5 units more");
        }

        [Case("PD-A18", "HMI restarted during a LAD test")]
        public static void A18(Rig rig, Result t)
        {
            rig.EnterAudit("PD-11", 0);
            rig.Flush();
            rig.Restart();
            t.Equal(5, rig.Hive.CurrentState, "state after the restart");
            rig.Hive.SendUnit(rig.Unit("SN00000001"));
            Ui.Until(() => rig.Gateway.Of("machinedata").Count > 0, 1500);
            Gateway.Received sent = rig.Gateway.Of("machinedata").FirstOrDefault();
            t.Check(sent == null || sent.Body["data"]["audit"] != null, "a unit is not sent as an ordinary unit without the audit keys", sent != null ? sent.Json : null);
        }

        [Case("PD-A19", "HMI restarted during a LAD test: the test goes on")]
        public static void A19(Rig rig, Result t)
        {
            rig.EnterAudit("PD-11", 2);
            long series = rig.Hive.Audit.TestSeriesId;
            Units(rig, 4);
            rig.Flush();
            rig.Restart();
            t.Equal("PD-11", rig.Hive.RootError.Code, "code");
            t.Equal("4 " + series, rig.Hive.Audit.UnitsTested + " " + rig.Hive.Audit.TestSeriesId, "units and TestSeriesID");
            Units(rig, 5);
            t.Equal(0, Ui.Open<ChoiceDialog>().Count, "pop-ups after 9 units");
            Units(rig, 1);
            Ui.Wait<ChoiceDialog>();
        }

        [Case("PD-A20", "HMI restarted during PD-13 or PD-14: the test has to be started again")]
        public static void A20(Rig rig, Result t)
        {
            rig.EnterPose();
            rig.Flush();
            rig.Restart();
            t.Equal("PD-14", rig.Hive.RootError.Code, "code");
            t.Check(rig.Hive.Audit.IsFinished && rig.Hive.Audit.FailedBecause != null, "the calibration is ended as not completed");
            HiveStateDialog states = rig.OpenChip();
            t.Check(!Ui.Enabled(states, "PlannedButton"), "PD-17 cannot follow a calibration that was not completed");
            t.Check(Ui.Enabled(states, "RunningButton"), "Running can be chosen");
            Ui.Cancel(states);
            rig.GoRunning(Rig.Badge3);
            rig.EnterAudit("PD-13", 0);
            rig.Flush();
            rig.Restart();
            t.Check(rig.Hive.Audit.IsFinished, "the CCD test is ended: its first capture is not kept");
        }

        [Case("PD-A21", "No downtime is carried over once HIVE left it")]
        public static void A21(Rig rig, Result t)
        {
            rig.Enter("PD-03");
            rig.GoRunning();
            rig.Flush();
            rig.Restart();
            t.Equal(1, rig.Hive.CurrentState, "state after the restart");
            t.Check(rig.Hive.RootError == null, "no downtime code", rig.Hive.RootError);
            rig.AlarmOn("E1");
            rig.Flush();
            rig.Restart();
            t.Equal("M03CVSO-01", rig.Hive.RootError.Code, "code of an unplanned downtime after a restart");
            t.Check(!Ui.Enabled(rig.OpenChip(), "PlannedButton"), "unplanned downtime still cannot become planned");
        }

        [Case("PD-A22", "Damaged downtime file")]
        public static void A22(Rig rig, Result t)
        {
            rig.Enter("PD-03");
            rig.Flush();
            System.IO.File.WriteAllText(System.IO.Path.Combine(rig.Folder, "HiveDowntime.json"), "{ \"Error\": {");
            rig.Restart();
            t.Equal(5, rig.Hive.CurrentState, "state after the restart");
            t.Check(rig.Hive.RootError == null, "the code is unknown, not wrong", rig.Hive.RootError);
        }

        // ---------- 4. after each option ----------

        private static void Direct(Rig rig, Result t, string code, string details = null)
        {
            if (code == "PD-05") rig.Mes.IsConfigured = false;
            rig.Running();
            int before = rig.States().Count;
            rig.Choose(code, details);
            Ui.Wait<OperatorDialog>();
            t.Equal(before, rig.States().Count, "payloads before the badge");
            Rig.Swipe();
            t.Equal(before + 1, rig.States().Count, "payloads after the badge");
            JObject p = rig.Last();
            IsState(t, p, 5, 1, code);
            NameIs(t, code, (string)p["data"]["error_message"], "error_message");
            t.Check(!string.IsNullOrWhiteSpace((string)p["data"]["error_detail"]), "error_detail is filled");
            if (details != null) t.Equal(details, p["data"]["error_detail"], "error_detail");
            bool star = V54[code].Value && code != "PD-10";
            if (code != "PD-17")
                t.Equal(star, Rig.Options(rig.OpenPlanned())["PD-17"] == null, "PD-17 possible afterwards");
            t.Seen.Add(p["data"]["code"] + " / " + p["data"]["error_message"] + " / " + p["data"]["error_detail"]);
        }

        [Case("PD-B01", "PD-01 Daily Maintenance")] public static void B01(Rig r, Result t) { Direct(r, t, "PD-01"); }
        [Case("PD-B03", "PD-03 Needle Change")] public static void B03(Rig r, Result t) { Direct(r, t, "PD-03"); }
        [Case("PD-B05", "PD-05 Stress Test")] public static void B05(Rig r, Result t) { Direct(r, t, "PD-05"); }
        [Case("PD-B06", "PD-06 Laser Calibration")] public static void B06(Rig r, Result t) { Direct(r, t, "PD-06"); }
        [Case("PD-B07", "PD-07 Consumable Part Replacement")] public static void B07(Rig r, Result t) { Direct(r, t, "PD-07"); }
        [Case("PD-B09", "PD-09 Weekly Maintenance")]
        public static void B09(Rig rig, Result t)
        {
            t.Check(PlannedDowntimeReason.Find("PD-09") == null, "not offered");
            t.Changed.Add("not offered: v5.6 merged it into PD-01 Maintenance");
        }
        [Case("PD-B10", "PD-10 Glue Weighing")] public static void B10(Rig r, Result t) { Direct(r, t, "PD-10"); }
        [Case("PD-B16", "PD-16 24hr Dry Run")] public static void B16(Rig r, Result t) { Direct(r, t, "PD-16"); }
        [Case("PD-B17", "PD-17 Tuning/Debug Material Run")] public static void B17(Rig r, Result t) { Direct(r, t, "PD-17"); }
        [Case("PD-B99", "PD-99 Other")] public static void B99(Rig r, Result t) { Direct(r, t, "PD-99", "Clean the cabinet"); }
        [Case("PD-B100", "PD-100 Offline Processing")] public static void B100(Rig r, Result t) { Direct(r, t, "PD-100", "DOE 12, 40 units"); }

        [Case("PD-B18", "PD-18 to PD-21, the ORBIT codes of v5.6")]
        public static void B18(Rig rig, Result t)
        {
            rig.Running();
            // v5.6 p.38: names, and none has the "*".
            foreach (var row in new Dictionary<string, string> { { "PD-18", "ORBIT Image Cleanup" }, { "PD-19", "ORBIT Gripper replacement" },
                { "PD-20", "ORBIT Holder replacement" }, { "PD-21", "ORBIT Lens clean check" } })
            {
                rig.Enter(row.Key);
                JObject p = rig.Last();
                IsState(t, p, 5, 1, row.Key);
                t.Equal(row.Value, p["data"]["error_message"], "error_message");
                PlannedDowntimeDialog list = rig.OpenPlanned();
                t.Check(Rig.Options(list)["PD-17"] != null, "PD-17 does not follow " + row.Key);
                Ui.Cancel(list);
                rig.GoRunning();
            }
        }

        // ---------- PD-02 ----------

        [Case("PD02-01", "Glue change recorded and reported")]
        public static void Pd0201(Rig rig, Result t)
        {
            rig.SetGantry("Front", g => g.GlueSn = "OLDFRONT000001");
            rig.SetGantry("Rear", g => g.GlueSn = "OLDREAR0000001");
            rig.Running();
            ProcedureDialog dialog = rig.OpenGlue(Rig.Badge2, "NEWGLUE000001");
            t.Equal("OLDFRONT000001", Ui.Get(() => Ui.Row<TextBlock>(dialog, "Old Front glue SN:").Text), "old SN shown");
            Ui.Click(dialog, "OkButton");
            Ui.WaitClosed(dialog);
            JObject p = rig.Last();
            IsState(t, p, 5, 1, "PD-02");
            t.Equal("Glue Change", p["data"]["error_message"], "error_message");
            t.Equal("NEWGLUE000001", rig.Gantry("Front").GlueSn, "Front glue SN");
            t.Equal("OLDREAR0000001", rig.Gantry("Rear").GlueSn, "Rear glue SN");
            t.Check(rig.Gantry("Front").PurgeIndexResetPending && !rig.Gantry("Rear").PurgeIndexResetPending, "purge_idx restarts for the Front gantry only");
            t.Seen.Add((string)p["data"]["error_detail"]);
        }

        [Case("PD02-02", "OK needs the badge and an SN")]
        public static void Pd0202(Rig rig, Result t)
        {
            rig.Running();
            ProcedureDialog dialog = rig.OpenGlue(null, "NEWGLUE000001");
            t.Check(!Ui.Enabled(dialog, "OkButton"), "OK is disabled without a badge");
            Ui.Cancel(dialog);
            dialog = rig.OpenGlue(Rig.Badge2, null);
            t.Check(!Ui.Enabled(dialog, "OkButton"), "OK is disabled without an SN");
        }

        [Case("PD02-03", "Typed or short SN refused")]
        public static void Pd0203(Rig rig, Result t)
        {
            rig.Running();
            ProcedureDialog dialog = rig.OpenGlue(Rig.Badge2, null);
            TextBox box = Ui.Row<TextBox>(dialog, "New Front glue SN:");
            Ui.TypeByHand(box, "NEWGLUE000001");
            t.Equal("", Ui.Get(() => box.Text), "text after typing by hand");
            Ui.Scan(box, "123");
            t.Equal("", Ui.Get(() => box.Text), "text after a 3 character SN");
            t.Check(!Ui.Enabled(dialog, "OkButton"), "OK is disabled");
        }

        [Case("PD02-04", "Cancel after scanning")]
        public static void Pd0204(Rig rig, Result t)
        {
            rig.SetGantry("Front", g => g.GlueSn = "OLDFRONT000001");
            rig.Running();
            int before = rig.States().Count;
            Ui.Cancel(rig.OpenGlue(Rig.Badge2, "NEWGLUE000001"));
            t.Equal("OLDFRONT000001", rig.Gantry("Front").GlueSn, "recorded glue SN");
            t.Equal(before, rig.States().Count, "number of machine_state payloads");
        }

        // ---------- PD-04 ----------

        private static ProcedureDialog OpenValve(Rig rig, string sn)
        {
            rig.Choose("PD-04");
            ProcedureDialog dialog = Ui.Wait<ProcedureDialog>();
            Ui.Scan(Ui.Row<TextBox>(dialog, "Operator:"), Rig.Badge2);
            if (sn != null) Ui.Scan(Ui.Row<TextBox>(dialog, "New valve SN:"), sn);
            return dialog;
        }

        /// <summary>The Front valve model is one whose SN is inside its controller (S3.1.2).</summary>
        private static void InternalSnModel(Rig rig)
        {
            rig.Store.ValveModels.First(m => m.Name == "Others").InternalSn = true;
            rig.SetGantry("Front", g => { g.ValveModel = "Others"; g.ValveSn = "XXX-YYY-000009_230101"; g.ValveInternalSn = "XXX-YYY-009"; });
        }

        [Case("PD04-01", "Valve with a QR label")]
        public static void Pd0401(Rig rig, Result t)
        {
            rig.SetGantry("Front", g => { g.ValveModel = "Others"; g.ValveSn = "ABC-DEF-001_230101"; });
            rig.Running();
            ProcedureDialog dialog = OpenValve(rig, "ABC-DEF-002_240202");
            t.Equal("ABC-DEF-001_230101", Ui.Get(() => Ui.Row<TextBlock>(dialog, "Old valve SN:").Text), "old SN shown");
            Ui.Click(dialog, "OkButton");
            Ui.WaitClosed(dialog);
            IsState(t, rig.Last(), 5, 1, "PD-04");
            t.Equal("GET_RUBBERBODY_USED_INFO ABC-DEF-002_240202", string.Join("; ", rig.Mes.Commands), "MES requests");
            GantryConsumables front = rig.Gantry("Front");
            t.Equal("ABC-DEF-002_240202 7 8 9", front.ValveSn + " " + front.ValveUnitsProduced + " " + front.ValveCycles + " " + front.ValveDispenseSeconds, "recorded valve and counters");
        }

        [Case("PD04-02", "SN of another valve model")]
        public static void Pd0402(Rig rig, Result t)
        {
            rig.SetGantry("Front", g => g.ValveModel = "Others");
            rig.Running();
            ProcedureDialog dialog = OpenValve(rig, "EFD-PICO-001_240101");
            t.Equal("Valve model selection error, pls select the correct valve model on the settings page.", Ui.Text(dialog, "MessageText"), "message");
            t.Equal("", Ui.Get(() => Ui.Row<TextBox>(dialog, "New valve SN:").Text), "text in the box");
            t.Check(!Ui.Enabled(dialog, "OkButton"), "OK is disabled");
        }

        [Case("PD04-03", "MES refuses the valve")]
        public static void Pd0403(Rig rig, Result t)
        {
            rig.SetGantry("Front", g => { g.ValveModel = "Others"; g.ValveSn = "ABC-DEF-001_230101"; });
            rig.Mes.Answer("GET_RUBBERBODY_USED_INFO", false, "NG:valve unknown");
            rig.Running();
            int before = rig.States().Count;
            ProcedureDialog dialog = OpenValve(rig, "ABC-DEF-002_240202");
            Ui.Click(dialog, "OkButton");
            Ui.Settle(200);
            t.Check(Ui.Get(() => dialog.IsVisible), "the dialog stays open");
            t.Check(Ui.Text(dialog, "MessageText").Contains("NG:valve unknown"), "MES's text is shown", Ui.Text(dialog, "MessageText"));
            t.Equal("ABC-DEF-001_230101", rig.Gantry("Front").ValveSn, "recorded valve SN");
            t.Equal(before, rig.States().Count, "number of machine_state payloads");
        }

        [Case("PD04-04", "Valve with an internal SN: MES order")]
        public static void Pd0404(Rig rig, Result t)
        {
            InternalSnModel(rig);
            rig.ReadValveSerial = gantry => gantry == 0 ? "XXX-YYY-001" : "OTHER-GANTRY";
            rig.Running();
            ProcedureDialog dialog = OpenValve(rig, null);
            Ui.Until(() => Ui.Enabled(dialog, "OkButton"), 2000);
            Ui.Click(dialog, "OkButton");
            Ui.WaitClosed(dialog);
            t.Equal("GET_RUBBERBODY_SN XXX-YYY-001; GET_RUBBERBODY_USED_INFO XXX-YYY-000001_240101", string.Join("; ", rig.Mes.Commands), "MES requests");
            t.Equal("XXX-YYY-000001_240101", rig.Gantry("Front").ValveSn, "recorded standard SN");
            t.Equal("XXX-YYY-001", rig.Gantry("Front").ValveInternalSn, "recorded internal SN");
        }

        [Case("PD04-05", "Internal SN is read from the controller")]
        public static void Pd0405(Rig rig, Result t)
        {
            InternalSnModel(rig);
            rig.ReadValveSerial = gantry => "XXX-YYY-00" + (gantry + 1);
            rig.Running();
            ProcedureDialog dialog = OpenValve(rig, null);
            Ui.Settle(500);
            string shown = Ui.Get(() => Ui.Row<TextBox>(dialog, "New valve SN:").Text);
            t.Equal("XXX-YYY-001", shown, "new SN filled in from the controller");
            Ui.Scan(Ui.Row<TextBox>(dialog, "New valve SN:"), "SCANNED-SN-9");
            t.Equal("XXX-YYY-001", Ui.Get(() => Ui.Row<TextBox>(dialog, "New valve SN:").Text), "SN after scanning another one");
        }

        [Case("PD04-07", "The controller's SN cannot be read")]
        public static void Pd0407(Rig rig, Result t)
        {
            InternalSnModel(rig);
            bool broken = true;
            rig.ReadValveSerial = gantry => { if (broken) throw new InvalidOperationException("controller offline"); return "XXX-YYY-001"; };
            rig.Running();
            int before = rig.States().Count;
            ProcedureDialog dialog = OpenValve(rig, null);
            Ui.Settle(500);
            t.Check(!Ui.Enabled(dialog, "OkButton"), "OK is disabled");
            t.Check(Ui.Get(() => Ui.All<TextBlock>(dialog).Any(b => b.Text.Contains("controller offline"))), "the reason is shown");
            t.Equal(before, rig.States().Count, "number of machine_state payloads");
            broken = false;
            Ui.Do(() => Ui.All<Button>(dialog).First(b => (b.Content as string) == "Read again").RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)));
            t.Check(Ui.Until(() => Ui.Enabled(dialog, "OkButton"), 2000), "OK is enabled after reading again");
        }

        [Case("PD04-08", "Controller SN not provided by the PLC: scanned")]
        public static void Pd0408(Rig rig, Result t)
        {
            InternalSnModel(rig);
            rig.Running();
            ProcedureDialog dialog = OpenValve(rig, "XXX-YYY-001");
            t.Check(Ui.Enabled(dialog, "OkButton"), "PD-04 can still be done with the scanner");
            t.Check(Ui.Text(dialog, "InfoText").Contains("does not give"), "the dialog says why", Ui.Text(dialog, "InfoText"));
        }

        [Case("PD04-06", "5 minute check of the internal SN")]
        public static void Pd0406(Rig rig, Result t)
        {
            InternalSnModel(rig);
            var monitor = rig.Add(new ValveSerialMonitor(rig.Hive, rig.Store, i => "ANOTHER-SN", 5));
            rig.Enter("PD-01");
            t.Check(monitor.Check() == null, "paused in PD-01");
            rig.GoRunning();
            t.Check(monitor.Check() != null, "a different SN is found while Running");
            t.Equal(5, rig.Hive.CurrentState, "state");
            t.Check(rig.Hive.HmiStopRequested, "the PLC is asked to stop");
            rig.GoRunning();
            rig.EnterAudit("PD-11", 0);
            t.Check(monitor.Check() != null, "still checked in PD-11 (LAD)");
        }

        // ---------- PD-08 ----------

        [Case("PD08-01", "Material replacement")]
        public static void Pd0801(Rig rig, Result t)
        {
            rig.Running();
            rig.Choose("PD-08");
            ProcedureDialog dialog = Ui.Wait<ProcedureDialog>();
            Ui.Scan(Ui.Row<TextBox>(dialog, "Operator:"), Rig.Badge2);
            t.Check(!Ui.Enabled(dialog, "OkButton"), "OK is disabled without an SN");
            Ui.Scan(Ui.Row<TextBox>(dialog, "New Material SN:"), "MAT123456");
            Ui.Click(dialog, "OkButton");
            Ui.WaitClosed(dialog);
            IsState(t, rig.Last(), 5, 1, "PD-08");
            t.Equal("MAT123456", rig.Store.Materials["Material"], "recorded material SN");
        }

        [Case("PD08-02", "No PD-17 after PD-08")]
        public static void Pd0802(Rig rig, Result t)
        {
            t.Equal(null, rig.Hive.ChangeStateManually(5, Rig.Badge2, PlannedDowntimeReason.Find("PD-08").ToError(), 2), "refusal");
            t.Check(Rig.Options(rig.OpenPlanned())["PD-17"] != null, "PD-17 is disabled");
        }

        // ---------- PD-11 ----------

        private static void Units(Rig rig, int count) { for (int i = 0; i < count; i++) rig.Hive.UnitProcessed("U" + i); Ui.Settle(250); }

        [Case("PD11-01", "LAD starts an audit run")]
        public static void Pd1101(Rig rig, Result t)
        {
            rig.Running();
            rig.EnterAudit("PD-11", 0);
            IsState(t, rig.Last(), 5, 1, "PD-11");
            t.Equal("1 1", rig.Hive.Audit.Mode + " " + rig.Hive.Audit.OperatorIndex, "Mode and Operator_ID");
            t.Seen.Add((string)rig.Last()["data"]["error_detail"]);
        }

        [Case("PD11-02", "Audit keys in machine_data")]
        public static void Pd1102(Rig rig, Result t)
        {
            rig.EnterAudit("PD-11", 1);
            rig.Hive.SendUnit(rig.Unit("SN00000001"));
            Ui.Until(() => rig.Gateway.Of("machinedata").Count > 0, 3000);
            JToken data = rig.Gateway.Of("machinedata").Single().Body["data"];
            t.Check(data["audit"] != null && data["audit"].Type == JTokenType.Boolean && (bool)data["audit"], "audit is true (boolean)", data["audit"]);
            foreach (string key in new[] { "Mode", "Operator_ID", "TestSeriesID" })
                t.Check(data[key] != null && data[key].Type == JTokenType.Integer, key + " is a number", data[key]);
            t.Equal(2, data["Mode"], "Mode of GRR");
            t.Equal(5, data["hive_state"], "hive_state");
        }

        [Case("PD11-03", "Units per round")]
        public static void Pd1103(Rig rig, Result t)
        {
            int[] expected = { 32, 30, 10 };
            for (int analysis = 0; analysis < 3; analysis++)
            {
                rig.EnterAudit("PD-11", analysis);
                Units(rig, expected[analysis] - 1);
                t.Equal(0, Ui.Open<ChoiceDialog>().Count, "pop-ups after " + (expected[analysis] - 1) + " units");
                Units(rig, 1);
                ChoiceDialog done = Ui.Wait<ChoiceDialog>();
                t.Seen.Add(Ui.Text(done, "MessageText"));
                Ui.Cancel(done);
                Ui.CloseMessage();
                rig.GoRunning();
            }
            t.Check(true, "");
        }

        [Case("PD11-04", "GRR operators 1, 2, 3")]
        public static void Pd1104(Rig rig, Result t)
        {
            rig.EnterAudit("PD-11", 1);
            long series = rig.Hive.Audit.TestSeriesId;
            for (int next = 2; next <= 3; next++)
            {
                Units(rig, 30);
                Rig.Pick(1);
                t.Equal(next, rig.Hive.Audit.OperatorIndex, "Operator_ID");
                t.Equal(series, rig.Hive.Audit.TestSeriesId, "TestSeriesID");
            }
            Units(rig, 30);
            ChoiceDialog last = Ui.Wait<ChoiceDialog>();
            t.Check(!Ui.Get(() => Ui.All<RadioButton>(last).Any(r => r.Content.ToString().Contains("Next operator"))), "no fourth operator");
        }

        [Case("PD11-05", "Continue with the same operator")]
        public static void Pd1105(Rig rig, Result t)
        {
            rig.EnterAudit("PD-11", 2);
            long series = rig.Hive.Audit.TestSeriesId;
            Units(rig, 10);
            Rig.Pick(0);
            t.Equal("0 1 " + series, rig.Hive.Audit.UnitsTested + " " + rig.Hive.Audit.OperatorIndex + " " + rig.Hive.Audit.TestSeriesId, "units, operator and series");
            Units(rig, 9);
            t.Equal(0, Ui.Open<ChoiceDialog>().Count, "pop-ups after 9 more units");
        }

        private static void FinishScs(Rig rig)
        {
            rig.EnterAudit("PD-11", 2);
            Units(rig, 10);
            Ui.Cancel(Ui.Wait<ChoiceDialog>());
            Ui.CloseMessage();
        }

        [Case("PD11-06", "Cancel ends the test, HIVE stays down")]
        public static void Pd1106(Rig rig, Result t)
        {
            FinishScs(rig);
            t.Equal(5, rig.Hive.CurrentState, "state");
            t.Equal("PD-11", rig.Hive.RootError.Code, "code");
            t.Check(rig.Hive.Audit.IsFinished, "the run is finished");
            t.Check(Rig.Options(rig.OpenPlanned())["PD-11"] != null, "PD-11 cannot be chosen again before Running");
        }

        [Case("PD11-07", "After Cancel the machine may not go on testing")]
        public static void Pd1107(Rig rig, Result t)
        {
            FinishScs(rig);
            t.Check(rig.Hive.HmiStopRequested, "the PLC is asked to stop the machine", "no stop request");
            rig.Hive.SendUnit(rig.Unit("SN00000099"));
            Ui.Until(() => rig.Gateway.Of("machinedata").Count > 0, 1500);
            Gateway.Received sent = rig.Gateway.Of("machinedata").FirstOrDefault();
            t.Check(sent == null || sent.Body["data"]["audit"] != null, "a further unit is not sent as an ordinary unit", sent != null ? sent.Json : null);
            t.Check(Ui.CloseMessage().Contains("SN00000099"), "the operator is told");
            rig.GoRunning();
            t.Check(!rig.Hive.HmiStopRequested, "the stop request ends with Running");
            rig.Hive.SendUnit(rig.Unit("SN00000100"));
            t.Check(Ui.Until(() => rig.Gateway.Of("machinedata").Count == 1, 3000), "units are sent again when Running");
        }

        [Case("PD11-10", "Exit chosen at the end of the round, badge cancelled")]
        public static void Pd1110(Rig rig, Result t)
        {
            rig.EnterAudit("PD-11", 2);
            Units(rig, 10);
            Rig.Pick(1);
            Ui.Cancel(Ui.Wait<OperatorDialog>());
            Ui.Wait<ChoiceDialog>();
            t.Equal(1, Ui.Open<ChoiceDialog>().Count, "the question is asked again; pop-ups open");
            Rig.Pick(1);
            Rig.Swipe();
            t.Equal(1, rig.Hive.CurrentState, "state");
        }

        [Case("PD11-08", "One pop-up when more units finish")]
        public static void Pd1108(Rig rig, Result t)
        {
            rig.EnterAudit("PD-11", 2);
            Units(rig, 12);
            t.Equal(1, Ui.Open<ChoiceDialog>().Count, "round-complete pop-ups open after 12 of 10 units");
        }

        [Case("PD11-09", "New TestSeriesID for a new run")]
        public static void Pd1109(Rig rig, Result t)
        {
            rig.EnterAudit("PD-11", 2);
            long first = rig.Hive.Audit.TestSeriesId;
            rig.GoRunning();
            t.Check(rig.Hive.Audit == null, "the run ends with Running");
            Thread.Sleep(1100);
            rig.EnterAudit("PD-11", 2);
            t.Check(rig.Hive.Audit.TestSeriesId != first, "another TestSeriesID", rig.Hive.Audit.TestSeriesId);
        }

        // ---------- PD-12 ----------

        private static ProcedureDialog OpenNozzle(Rig rig, string nozzle, string valve)
        {
            rig.Choose("PD-12");
            ProcedureDialog dialog = Ui.Wait<ProcedureDialog>();
            Ui.Scan(Ui.Row<TextBox>(dialog, "Operator:"), Rig.Badge2);
            if (nozzle != null) Ui.Scan(Ui.Row<TextBox>(dialog, "New nozzle SN:"), nozzle);
            if (valve != null) Ui.Scan(Ui.Row<TextBox>(dialog, "Valve SN (scan to confirm):"), valve);
            return dialog;
        }

        private static void ValveFitted(Rig rig, string nozzle = "")
        {
            rig.SetGantry("Front", g => { g.ValveModel = "Others"; g.ValveSn = "ABC-DEF-001_230101"; g.NozzleSn = nozzle; });
        }

        private static void ChangeNozzle(Rig rig)
        {
            ValveFitted(rig, "OLDNOZZLE1");
            ProcedureDialog dialog = OpenNozzle(rig, "NEWNOZZLE1", "ABC-DEF-001_230101");
            Ui.Click(dialog, "CheckButton");
            Ui.Settle(200);
            Ui.Click(dialog, "OkButton");
            Ui.WaitClosed(dialog);
        }

        [Case("PD12-01", "Nozzle change with the MES check")]
        public static void Pd1201(Rig rig, Result t)
        {
            ValveFitted(rig, "OLDNOZZLE1");
            rig.Running();
            ProcedureDialog dialog = OpenNozzle(rig, "NEWNOZZLE1", "ABC-DEF-001_230101");
            t.Check(!Ui.Enabled(dialog, "OkButton"), "OK is disabled before the MES check");
            Ui.Click(dialog, "CheckButton");
            Ui.Settle(200);
            t.Check(Ui.Enabled(dialog, "OkButton"), "OK is enabled after MES says true", Ui.Text(dialog, "MessageText"));
            t.Equal(2, rig.Mes.Commands.Count, "number of MES requests");
            t.Check(rig.Mes.Commands[0].StartsWith("GET_RUBBER_VALVE_STATUS") && rig.Mes.Commands[1].StartsWith("UPDATE_RUBBER_BODY_SN"), "order of the MES requests", string.Join("; ", rig.Mes.Commands));
            t.Equal("OLDNOZZLE1", rig.Gantry("Front").NozzleSn, "recorded nozzle before OK");
            Ui.Click(dialog, "OkButton");
            Ui.WaitClosed(dialog);
            IsState(t, rig.Last(), 5, 1, "PD-12");
            t.Equal("NEWNOZZLE1 168 75", rig.Gantry("Front").NozzleSn + " " + rig.Gantry("Front").NozzleMaintainHours + " " + rig.Gantry("Front").NozzleRemainingHours, "recorded nozzle and health");
            t.Seen.Add(string.Join("; ", rig.Mes.Commands));
        }

        [Case("PD12-02", "First change shows 0000")]
        public static void Pd1202(Rig rig, Result t)
        {
            ValveFitted(rig);
            ProcedureDialog dialog = OpenNozzle(rig, null, null);
            t.Equal("0000", Ui.Get(() => Ui.Row<TextBlock>(dialog, "Old nozzle SN:").Text), "old SN shown");
        }

        [Case("PD12-03", "Nozzle without a QR label may be typed")]
        public static void Pd1203(Rig rig, Result t)
        {
            ValveFitted(rig);
            ProcedureDialog dialog = OpenNozzle(rig, null, null);
            TextBox box = Ui.Row<TextBox>(dialog, "New nozzle SN:");
            Ui.TypeByHand(box, "NOZZLE77");
            t.Equal("", Ui.Get(() => box.Text), "text when typed without ticking \"No QR label\"");
            Ui.Do(() =>
            {
                CheckBox tick = Ui.All<CheckBox>(dialog).First();
                tick.IsChecked = true;
                tick.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                box.Text = "NOZZLE77";
                Ui.Enter(box);
            });
            t.Equal("NOZZLE77", Ui.Get(() => box.Text), "text when typed with it ticked");
        }

        [Case("PD12-04", "Wrong valve: no MES request")]
        public static void Pd1204(Rig rig, Result t)
        {
            ValveFitted(rig);
            ProcedureDialog dialog = OpenNozzle(rig, "NEWNOZZLE1", "ABC-DEF-999_230101");
            t.Check(!Ui.Enabled(dialog, "CheckButton"), "To MES Check is disabled");
            t.Check(!Ui.Enabled(dialog, "OkButton"), "OK is disabled");
            t.Equal(0, rig.Mes.Commands.Count, "number of MES requests");
            t.Seen.Add(Ui.Text(dialog, "MessageText"));
        }

        [Case("PD12-05", "MES refuses the nozzle")]
        public static void Pd1205(Rig rig, Result t)
        {
            ValveFitted(rig, "OLDNOZZLE1");
            rig.Running();
            int before = rig.States().Count;
            foreach (string command in new[] { "GET_RUBBER_VALVE_STATUS", "UPDATE_RUBBER_BODY_SN" })
            {
                MesResult good = rig.Mes.Answers[command];
                rig.Mes.Answer(command, false, "NG:" + command);
                ProcedureDialog dialog = OpenNozzle(rig, "NEWNOZZLE1", "ABC-DEF-001_230101");
                Ui.Click(dialog, "CheckButton");
                Ui.Settle(200);
                t.Check(!Ui.Enabled(dialog, "OkButton"), "OK stays disabled when " + command + " is false");
                t.Check(Ui.Text(dialog, "MessageText").Contains("NG:" + command), "MES's text is shown", Ui.Text(dialog, "MessageText"));
                Ui.Cancel(dialog);
                rig.Mes.Answers[command] = good;
            }
            t.Equal("OLDNOZZLE1", rig.Gantry("Front").NozzleSn, "recorded nozzle");
            t.Equal(before, rig.States().Count, "number of machine_state payloads");
        }

        [Case("PD12-06", "Health check before the first unit")]
        public static void Pd1206(Rig rig, Result t)
        {
            rig.Add(new NozzleHealthGuard(rig.Hive, rig.Procedures)).Start();
            ChangeNozzle(rig);
            rig.Mes.Commands.Clear();
            rig.GoRunning();
            t.Check(Ui.Until(() => rig.Mes.Commands.Count > 0, 3000) && rig.Mes.Commands[0].StartsWith("GET_RUBBER_VALVE_STATUS"), "MES is asked for the health on Running");
            Ui.Settle(300);
            t.Equal(1, rig.Hive.CurrentState, "state");
        }

        [Case("PD12-07", "No health left at the first unit: PD-12 by itself")]
        public static void Pd1207(Rig rig, Result t)
        {
            rig.Add(new NozzleHealthGuard(rig.Hive, rig.Procedures)).Start();
            ChangeNozzle(rig);
            rig.Mes.Answer("GET_RUBBER_VALVE_STATUS", true, "OK:CHECK_OK,MAINTAIN_TIME=168,REMAINING_TIME=0");
            rig.GoRunning();
            t.Check(Ui.Until(() => rig.Hive.CurrentState == 5, 3000), "Downtime", rig.Hive.CurrentState);
            IsState(t, rig.Last(), 5, 1, "PD-12");
            t.Check(rig.Hive.HmiStopRequested, "the PLC is asked to stop");
        }

        [Case("PD12-08", "Nozzle health asked again during production")]
        public static void Pd1208(Rig rig, Result t)
        {
            // An "hour" of 2 seconds.
            rig.Add(new NozzleHealthGuard(rig.Hive, rig.Procedures, TimeSpan.FromSeconds(2))).Start();
            ChangeNozzle(rig);
            rig.GoRunning();
            t.Check(Ui.Until(() => rig.Mes.Commands.Count >= 4, 6000), "MES is asked again while Running", rig.Mes.Commands.Count);
            t.Equal(1, rig.Hive.CurrentState, "state with health left");
            rig.Mes.Answer("GET_RUBBER_VALVE_STATUS", true, "OK:CHECK_OK,MAINTAIN_TIME=168,REMAINING_TIME=11.5");
            t.Check(Ui.Until(() => rig.Gantry("Front").NozzleRemainingHours == 11.5, 6000), "the health the 4 h / 2 h prompts use is up to date", rig.Gantry("Front").NozzleRemainingHours);
            rig.Mes.Answer("GET_RUBBER_VALVE_STATUS", true, "OK:CHECK_OK,MAINTAIN_TIME=168,REMAINING_TIME=0");
            t.Check(Ui.Until(() => rig.Hive.CurrentState == 5, 6000), "Downtime at 0 h", rig.Hive.CurrentState);
            IsState(t, rig.Last(), 5, 1, "PD-12");
            t.Check(rig.Hive.HmiStopRequested, "the PLC is asked to stop");
        }

        [Case("PD12-10", "After the machine went to PD-12 by itself")]
        public static void Pd1210(Rig rig, Result t)
        {
            rig.Add(new NozzleHealthGuard(rig.Hive, rig.Procedures)).Start();
            ChangeNozzle(rig);
            rig.Mes.Answer("GET_RUBBER_VALVE_STATUS", true, "OK:CHECK_OK,MAINTAIN_TIME=168,REMAINING_TIME=0");
            rig.GoRunning();
            Ui.Until(() => rig.Hive.CurrentState == 5, 3000);
            rig.Flush();
            rig.Restart();
            t.Check(rig.Hive.HmiStopRequested || rig.Hive.RootError.ProcedurePending, "still known after a restart");
            rig.Add(new NozzleHealthGuard(rig.Hive, rig.Procedures)).Start();
            Dictionary<string, string> options = Rig.Options(rig.OpenPlanned());
            Ui.CloseEverything();
            t.Check(options["PD-17"] != null, "PD-17 cannot follow before the nozzle is changed");
            t.Check(options["PD-12"] == null, "PD-12 can be chosen to do the change", options["PD-12"]);

            // Going to Running with the old nozzle: back to PD-12.
            rig.GoRunning();
            t.Check(Ui.Until(() => rig.Hive.CurrentState == 5, 3000), "Running with the old nozzle goes back to PD-12", rig.Hive.CurrentState);

            rig.Mes.Answer("GET_RUBBER_VALVE_STATUS", true, "OK:CHECK_OK,MAINTAIN_TIME=168,REMAINING_TIME=168");
            ProcedureDialog dialog = OpenNozzle(rig, "THIRDNOZZLE", "ABC-DEF-001_230101");
            Ui.Click(dialog, "CheckButton");
            Ui.Settle(200);
            Ui.Click(dialog, "OkButton");
            Ui.WaitClosed(dialog);
            t.Equal("THIRDNOZZLE", rig.Gantry("Front").NozzleSn, "recorded nozzle");
            t.Check(!rig.Hive.HmiStopRequested, "the stop request is withdrawn for the debug units");
            t.Check(Rig.Options(rig.OpenPlanned())["PD-17"] == null, "PD-17 can follow now");
            Ui.CloseEverything();
            rig.GoRunning();
            Ui.Settle(500);
            t.Equal(1, rig.Hive.CurrentState, "state with the new nozzle");
        }

        [Case("PD12-12", "MES fails the nozzle during production")]
        public static void Pd1212(Rig rig, Result t)
        {
            var guard = rig.Add(new NozzleHealthGuard(rig.Hive, rig.Procedures));
            ValveFitted(rig, "NOZZLE12");
            rig.Mes.Answer("GET_RUBBER_VALVE_STATUS", true, "OK:CHECK_OK,MAINTAIN_TIME=168,REMAINING_TIME=75");
            rig.Running();
            t.Check(guard.CheckAsync(TimeSpan.Zero).Result, "75 h left passes");
            rig.Mes.Answer("GET_RUBBER_VALVE_STATUS", false, "NG:nozzle not registered");
            t.Check(!guard.CheckAsync(TimeSpan.Zero).Result, "refused by MES");
            t.Equal(5, rig.Hive.CurrentState, "state");
            t.Equal("PD-12", rig.Hive.RootError.Code, "code");
            t.Check(rig.Hive.RootError.Detail.Contains("nozzle not registered"), "MES's text is kept", rig.Hive.RootError.Detail);
            t.Equal(75.0, rig.Gantry("Front").NozzleRemainingHours, "the last known hours are not overwritten");
        }

        [Case("PD12-13", "HMI started while HIVE is Running")]
        public static void Pd1213(Rig rig, Result t)
        {
            ValveFitted(rig, "NOZZLE13");
            rig.Mes.Answer("GET_RUBBER_VALVE_STATUS", true, "OK:CHECK_OK,MAINTAIN_TIME=168,REMAINING_TIME=50");
            rig.Running();
            rig.Flush();
            rig.Restart();
            t.Equal(1, rig.Hive.CurrentState, "state after the restart");
            // The first check comes after a minute, or after the interval when that is shorter.
            rig.Add(new NozzleHealthGuard(rig.Hive, rig.Procedures, TimeSpan.FromSeconds(1))).Start();
            t.Check(Ui.Until(() => rig.Gantry("Front").NozzleRemainingHours == 50.0, 5000), "MES is asked without a switch to Running", rig.Gantry("Front").NozzleRemainingHours);
        }

        [Case("PD12-11", "One gantry taken out: the other goes on")]
        public static void Pd1211(Rig rig, Result t)
        {
            var guard = rig.Add(new NozzleHealthGuard(rig.Hive, rig.Procedures));
            ValveFitted(rig, "EXPIRED01");
            rig.Mes.Answer("GET_RUBBER_VALVE_STATUS", true, "OK:CHECK_OK,MAINTAIN_TIME=168,REMAINING_TIME=0");
            rig.Running();
            rig.TakeOut("21", true);
            t.Check(guard.CheckAsync(TimeSpan.Zero).Result, "the Front nozzle is not checked while its gantry is out");
            t.Equal(1, rig.Hive.CurrentState, "state");
            rig.TakeOut("21", false);
            t.Check(!guard.CheckAsync(TimeSpan.Zero).Result, "checked again once the gantry is back");
            t.Equal(5, rig.Hive.CurrentState, "state with the gantry back");
        }

        // ---------- PD-13 ----------

        [Case("PD13-01", "Repeatability types")]
        public static void Pd1301(Rig rig, Result t)
        {
            for (int type = 0; type < 3; type++)
            {
                rig.EnterAudit("PD-13", 0, type);
                t.Equal("PD-13", rig.Last()["data"]["code"], "code");
                t.Equal("front_delta_x_test" + (type + 1), RepeatabilityRun.Key("Front", "x", rig.Hive.Audit.TestNumber), "key");
                rig.GoRunning();
            }
        }

        [Case("PD13-02", "Captures per round")]
        public static void Pd1302(Rig rig, Result t)
        {
            foreach (int analysis in new[] { 0, 2 })
            {
                rig.EnterAudit("PD-13", analysis);
                Units(rig, 99);
                t.Equal(0, Ui.Open<ChoiceDialog>().Count, "pop-ups after 99");
                Units(rig, 1);
                Ui.Cancel(Ui.Wait<ChoiceDialog>());
                Ui.CloseMessage();
                rig.GoRunning();
            }
            rig.EnterAudit("PD-13", 1);
            for (int i = 0; i < 2; i++) { Units(rig, 30); Rig.Pick(1); }
            Units(rig, 30);
            Rig.Pick(1);
            t.Equal("3 10", rig.Hive.Audit.OperatorIndex + " " + rig.Hive.Audit.UnitsPerRound, "operator and size of the last round");
        }

        [Case("PD13-03", "Delta against the first capture")]
        public static void Pd1303(Rig rig, Result t)
        {
            var run = new RepeatabilityRun();
            t.Check(run.Add("Front", 1.00, 5) == null, "nothing for the first capture");
            t.Equal("0.02", Math.Round(run.Add("Front", 1.02, 5).DeltaX, 6), "delta of the second");
            t.Equal("0.03", Math.Round(run.Add("Front", 0.99, 5).DeltaX, 6), "delta of the third");
        }

        [Case("PD13-04", "Gateway answers for audit units")]
        public static void Pd1304(Rig rig, Result t)
        {
            rig.EnterAudit("PD-13", 0);
            foreach (int code in new[] { 1024, 1025 })
            {
                rig.Gateway.UnitAnswer = "{\"ErrorCode\":" + code + ",\"ErrorText\":\"x\",\"Result\":\"FAIL\",\"Status\":\"Error\"}";
                rig.Hive.SendUnit(rig.Unit("SN" + code + "000000"));
                Ui.Settle(700);
                t.Check(Ui.MessageText() == null, code + " counts as uploaded", Ui.MessageText());
            }
            rig.Gateway.UnitAnswer = "{\"ErrorCode\":1030,\"ErrorText\":\"other\",\"Result\":\"FAIL\",\"Status\":\"Error\"}";
            rig.Hive.SendUnit(rig.Unit("SN1030000000"));
            string message = Ui.CloseMessage();
            t.Check(message.Contains("1030"), "any other code is shown", message);
            t.Equal("PD-13", rig.Hive.RootError.Code, "code");
        }

        // ---------- PD-14 ----------

        [Case("PD14-01", "PD-14 only for Level 3")]
        public static void Pd1401(Rig rig, Result t)
        {
            rig.Session.Level = AccessLevel.Level2;
            PlannedDowntimeDialog list = rig.OpenPlanned();
            t.Check(Rig.Options(list)["PD-14"] != null, "disabled for Level 2");
            Ui.Cancel(list);
            rig.Session.Level = AccessLevel.Level3;
            t.Check(Rig.Options(rig.OpenPlanned())["PD-14"] == null, "enabled for Level 3");
        }

        [Case("PD14-02", "Badge and test SN")]
        public static void Pd1402(Rig rig, Result t)
        {
            rig.Running();
            rig.Choose("PD-14");
            Rig.Pick(0);
            ProcedureDialog dialog = Ui.Wait<ProcedureDialog>();
            TextBox badge = Ui.Row<TextBox>(dialog, "Operator:"), sn = Ui.Row<TextBox>(dialog, "Scanning SN:");
            Ui.Scan(badge, Rig.Badge2);
            t.Equal("", Ui.Get(() => badge.Text), "operator after a Level 2 badge");
            Ui.TypeByHand(sn, "TESTSN0001");
            t.Equal("", Ui.Get(() => sn.Text), "SN after typing by hand");
            Ui.Scan(badge, Rig.Badge3);
            Ui.Scan(sn, "TESTSN0001");
            Ui.Click(dialog, "OkButton");
            Ui.WaitClosed(dialog);
            IsState(t, rig.Last(), 5, 1, "PD-14");
            t.Equal("TESTSN0001", rig.Hive.Audit.TestSn, "test SN of the run");
        }

        [Case("PD14-03", "No other downtime during the calibration")]
        public static void Pd1403(Rig rig, Result t)
        {
            rig.EnterPose();
            HiveStateDialog states = rig.OpenChip();
            t.Check(!Ui.Enabled(states, "PlannedButton"), "Planned downtime is disabled");
            t.Check(!Ui.Enabled(states, "ManualButton"), "Manual downtime is disabled");
            if (Ui.Enabled(states, "RunningButton"))
                t.Questions.Add("Running can still be chosen (Level 3 badge). S3.5 p.14 says any manual change is disabled; it is also the only way out");
        }

        [Case("PD14-04", "Alarm during the calibration")]
        public static void Pd1404(Rig rig, Result t)
        {
            rig.EnterPose();
            rig.AlarmOn("E1");
            t.Check(rig.Hive.Audit != null && rig.Hive.Audit.FailedBecause != null, "the run is marked as failed");
        }

        [Case("PD14-05", "One calibration per run")]
        public static void Pd1405(Rig rig, Result t)
        {
            rig.EnterPose();
            Units(rig, 1);
            Ui.Wait<ChoiceDialog>();
            t.Check(true, "");
        }

        [Case("PD14-06", "PD-17 after the finished calibration")]
        public static void Pd1406(Rig rig, Result t)
        {
            rig.EnterPose();
            Units(rig, 1);
            Ui.Cancel(Ui.Wait<ChoiceDialog>());
            Ui.CloseMessage();
            HiveStateDialog states = rig.OpenChip();
            t.Check(Ui.Enabled(states, "PlannedButton"), "Planned downtime (PD-17) can be chosen", "disabled: " + Ui.Text(states, "PlannedNote"));
            Ui.Cancel(states);
            rig.Enter("PD-17");
            t.Equal("PD-17", rig.Last()["data"]["code"], "code");
            t.Check(!rig.Hive.HmiStopRequested, "the machine may run the debug units");
        }

        [Case("PD14-07", "No PD-17 after a failed calibration")]
        public static void Pd1407(Rig rig, Result t)
        {
            rig.EnterPose();
            rig.AlarmOn("E1");
            Units(rig, 1);
            Ui.Cancel(Ui.Wait<ChoiceDialog>());
            Ui.CloseMessage();
            t.Check(!Ui.Enabled(rig.OpenChip(), "PlannedButton"), "Planned downtime is disabled");
        }

        // ---------- PD-15 ----------

        private static void EnterHashKeys(Rig rig)
        {
            rig.Choose("PD-15");
            Rig.Swipe(Rig.Badge3);
            Ui.CloseMessage();
        }

        [Case("PD15-01", "PD-15 only for Level 3")]
        public static void Pd1501(Rig rig, Result t)
        {
            rig.Running();
            rig.Session.Level = AccessLevel.Level2;
            PlannedDowntimeDialog list = rig.OpenPlanned();
            t.Check(Rig.Options(list)["PD-15"] != null, "disabled for Level 2");
            Ui.Cancel(list);
            rig.Session.Level = AccessLevel.Level3;
            rig.Choose("PD-15");
            OperatorDialog badge = Ui.Wait<OperatorDialog>();
            Ui.Scan(BadgeBox(badge), Rig.Badge2);
            t.Check(!Ui.Enabled(badge, "OkButton"), "a Level 2 badge is refused");
            Rig.Swipe(Rig.Badge3);
            t.Seen.Add(Ui.CloseMessage());
            IsState(t, rig.Last(), 5, 1, "PD-15");
        }

        /// <summary>AudioSettingsViewModel.BuildTabs shows the Hash Key tab by this property.</summary>
        private static string PageCode(Rig rig)
        {
            using (var control = new HiveControl(rig.Hive, null, System.IO.Path.Combine(rig.Folder, "HiveControl.json"))) return control.CurrentDowntimeCode;
        }

        [Case("PD15-02", "Hash Key page only in PD-15")]
        public static void Pd1502(Rig rig, Result t)
        {
            t.Check(PageCode(rig) != "PD-15", "not before");
            EnterHashKeys(rig);
            t.Equal("PD-15", PageCode(rig), "code the page follows");
            rig.GoRunning();
            t.Check(PageCode(rig) != "PD-15", "not after");
        }

        [Case("PD15-03", "Hash Key page after a restart in PD-15")]
        public static void Pd1503(Rig rig, Result t)
        {
            EnterHashKeys(rig);
            rig.Flush();
            rig.Restart();
            t.Equal(5, rig.Hive.CurrentState, "state after the restart");
            t.Equal("PD-15", PageCode(rig), "code the page follows");
        }

        private static void HashCheck(Rig rig)
        {
            rig.Add(new HashKeyGuard(rig.Hive, rig.HashKeys, rig.Mes, true)).Start();
            EnterHashKeys(rig);
            rig.GoRunning();
            Ui.Until(() => rig.HashKeys.Checks > 0, 3000);
            Ui.Settle(300);
        }

        [Case("PD15-04", "MES refuses the hash keys")]
        public static void Pd1504(Rig rig, Result t)
        {
            rig.HashKeys.Check = new MesResult { Reached = true, Ok = false, Message = "NG;The Hash key alteration of this station has been detected" };
            HashCheck(rig);
            t.Equal(5, rig.Hive.CurrentState, "state");
            JObject p = rig.Last();
            t.Check(((string)p["data"]["error_detail"] ?? "").Contains("Hash key alteration"), "error_detail has MES's text", p["data"]["error_detail"]);
            t.Check(rig.Hive.HmiStopRequested, "the PLC is asked to stop");
        }

        [Case("PD15-05", "MES accepts the hash keys")]
        public static void Pd1505(Rig rig, Result t)
        {
            HashCheck(rig);
            t.Equal(1, rig.HashKeys.Checks, "number of checks");
            t.Equal(1, rig.Hive.CurrentState, "state");
        }

        // ---------- 5. PD-17 ----------

        [Case("PD17-01", "Which codes PD-17 may follow")]
        public static void Pd1701(Rig rig, Result t)
        {
            foreach (KeyValuePair<string, KeyValuePair<string, bool>> row in V54)
            {
                PlannedDowntimeReason reason = PlannedDowntimeReason.Find(row.Key);
                if (reason == null || row.Key == "PD-17" || row.Key == "PD-14") continue;   // PD-14: case PD14-06
                var machine = new HiveStateMachine(HiveStateMachine.Running, DateTime.Now) { LastGlueWeighingManual = () => true };
                machine.ChangeManually(5, Rig.Badge2, DateTime.Now, reason.ToError("x"), 2);
                string refused = machine.CheckManualChange(5, PlannedDowntimeReason.Find("PD-17").ToError());
                t.Check((refused == null) == row.Value.Value, row.Key + (row.Value.Value ? " allows PD-17" : " does not allow PD-17"), refused ?? "allowed");
            }
        }

        [Case("PD17-02", "PD-10 needs a manual weighing")]
        public static void Pd1702(Rig rig, Result t)
        {
            rig.Enter("PD-10");
            foreach (bool? manual in new bool?[] { true, false, null })
            {
                rig.Hive.LastGlueWeighingManual = () => manual;
                PlannedDowntimeDialog list = rig.OpenPlanned();
                t.Equal(manual == true, Rig.Options(list)["PD-17"] == null, "PD-17 possible, weighing " + (manual == null ? "unknown" : manual.Value ? "manual" : "automatic"));
                Ui.Cancel(list);
            }
        }

        [Case("PD17-03", "Pop-up at the 5th unit")]
        public static void Pd1703(Rig rig, Result t)
        {
            rig.Enter("PD-03");
            rig.Enter("PD-17");
            Units(rig, 4);
            t.Check(Ui.MessageText() == null, "no message after 4 units", Ui.MessageText());
            Units(rig, 1);
            string text = Ui.CloseMessage();
            t.Check(text.Contains("Running"), "the message asks for Running", text);
            Ui.Wait<HiveStateDialog>();
        }

        [Case("PD17-04", "Units after the limit")]
        public static void Pd1704(Rig rig, Result t)
        {
            rig.Enter("PD-03");
            rig.Enter("PD-17");
            Units(rig, 5);
            Ui.CloseMessage();
            Ui.Cancel(Ui.Wait<HiveStateDialog>());
            t.Check(rig.Hive.HmiStopRequested, "the PLC is asked to stop after the 5th unit");
            Units(rig, 2);
            t.Check(Ui.MessageText() != null, "the operator is warned again", rig.Hive.DebugUnits + " units counted");
            Ui.CloseMessage();
            Ui.Cancel(Ui.Wait<HiveStateDialog>());
            t.Check(Ui.MessageText() == null, "one pop-up for units that finish while it is open", Ui.MessageText());
            rig.Enter("PD-03");
            t.Check(!rig.Hive.HmiStopRequested, "the stop request ends with the next corrective action");
        }

        [Case("PD17-05", "New corrective action, new 5 units")]
        public static void Pd1705(Rig rig, Result t)
        {
            rig.Enter("PD-03");
            rig.Enter("PD-17");
            Units(rig, 3);
            t.Equal(3, rig.Hive.DebugUnits, "units counted");
            rig.Enter("PD-03");
            rig.Enter("PD-17");
            t.Equal(0, rig.Hive.DebugUnits, "units counted after the next corrective action");
        }
    }
}
