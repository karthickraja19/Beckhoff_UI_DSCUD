using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Controls;
using Newtonsoft.Json.Linq;
using Nova.Abstractions.Data;
using Nova.Abstractions.Machine;
using Nova.Abstractions.Services;
using Nova.Alarm;
using Nova.Core.Services;
using TwinCAT.Ads;

namespace Nova.Hive.Tests
{
    internal sealed class TestError : Exception { public TestError(string m) : base(m) { } }

    // ---------- stand-ins: the PLC connection, the gateway, MES, the badge list, the login ----------

    /// <summary>Never connects to anything. PLC states and alarms are handed in by <see cref="Rig"/>.</summary>
    internal sealed class NoPlc : IPlcConnection
    {
        public AdsClient Client { get { return null; } }
        public object SyncRoot { get; } = new object();
        public bool IsConnected { get { return false; } }
        public string Address { get { return "test"; } }
    }

    internal sealed class Gateway : IDisposable
    {
        public sealed class Received { public string Kind; public string Json; public JObject Body { get { return JObject.Parse(Json); } } }

        private readonly HttpListener _listener = new HttpListener();
        private readonly List<Received> _all = new List<Received>();
        public string Url { get; }
        public int UnitStatus = 200;
        public int UnitDelay;
        public int StateStatus = 200;
        public string UnitAnswer = "{\"ErrorCode\":null,\"ErrorText\":null,\"Result\":\"PASS\",\"Status\":\"Success machinedata logged\"}";

        public Gateway()
        {
            var probe = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
            probe.Start();
            int port = ((IPEndPoint)probe.LocalEndpoint).Port;
            probe.Stop();
            Url = "http://localhost:" + port;
            _listener.Prefixes.Add(Url + "/");
            _listener.Start();
            Task.Run(() => Listen());
        }

        private void Listen()
        {
            while (_listener.IsListening)
            {
                try
                {
                    HttpListenerContext call = _listener.GetContext();
                    string text = new StreamReader(call.Request.InputStream, Encoding.UTF8).ReadToEnd();
                    string kind = call.Request.Url.Segments.Last();
                    if (kind == "machinedata")
                        text = Regex.Match(text, "name=\"?jsondata\"?\\s*\\r\\n(?:[^\\r\\n]+\\r\\n)*\\r\\n(.*?)\\r\\n--", RegexOptions.Singleline).Groups[1].Value;
                    lock (_all) _all.Add(new Received { Kind = kind, Json = text });
                    if (kind == "machinedata" && UnitDelay > 0) { Task.Delay(UnitDelay).ContinueWith(x => { try { call.Response.Close(); } catch (Exception) { } }); continue; }
                    call.Response.StatusCode = kind == "machinedata" ? UnitStatus : StateStatus;
                    byte[] answer = Encoding.UTF8.GetBytes(kind == "machinedata" ? UnitAnswer
                        : "{\"ErrorCode\":null,\"ErrorText\":null,\"Status\":\"Success " + kind + " logged\"}");
                    call.Response.OutputStream.Write(answer, 0, answer.Length);
                    call.Response.Close();
                }
                catch (Exception) { if (!_listener.IsListening) return; }
            }
        }

        public List<Received> Of(string kind) { lock (_all) return _all.Where(r => r.Kind == kind).ToList(); }
        public void Dispose() { _listener.Close(); }
    }

    internal sealed class FakeMes : IMesClient
    {
        public bool IsConfigured { get; set; } = true;
        public string TerminalName { get { return "TEST_TERMINAL"; } }
        public readonly List<string> Commands = new List<string>();
        public readonly List<string> States = new List<string>();
        public readonly Dictionary<string, MesResult> Answers = new Dictionary<string, MesResult>();

        // The success answers printed in S3.1 and S3.3.
        public FakeMes()
        {
            Answer("GET_RUBBERBODY_SN", true, "RubberBodySn=XXX-YYY-000001_240101");
            Answer("GET_RUBBERBODY_USED_INFO", true, "OK:Units_Produced=7,Valve_Cycles=8,Total_Dispense_Time=9");
            Answer("GET_RUBBER_VALVE_STATUS", true, "OK:CHECK_OK,MAINTAIN_TIME=168,REMAINING_TIME=75");
            Answer("UPDATE_RUBBER_BODY_SN", true, "OK:UPDATE_RubberBodySn_OK");
        }

        public void Answer(string command, bool ok, string text) { Answers[command] = new MesResult { Reached = true, Ok = ok, Message = text }; }

        public Task<MesResult> GetCmdResultAsync(string command, string serialNumber, string testData = "", string results = "", string empNo = "", string terminalName = null)
        {
            lock (Commands) Commands.Add(command + " " + serialNumber);
            return Task.FromResult(Answers[command]);
        }

        public Task<MesResult> PostMachineStateAsync(string json)
        {
            lock (States) States.Add(json);
            return Task.FromResult(new MesResult { Reached = true, Ok = true, Message = "" });
        }
    }

    internal sealed class FakeAccess : IAccessControlService
    {
        public string TerminalName { get { return "TEST_TERMINAL"; } }
        public string SoftwareType { get { return "Main"; } }
        public Task<AccessCheckResult> CheckApproverAsync(string uid) { return CheckAccessAsync(uid); }
        public Task<AccessCheckResult> CheckAccessAsync(string uid)
        {
            AccessLevel level = uid == Rig.Badge1 ? AccessLevel.Level1 : uid == Rig.Badge2 ? AccessLevel.Level2
                : uid == Rig.Badge3 ? AccessLevel.Level3 : AccessLevel.None;
            return Task.FromResult(level == AccessLevel.None
                ? AccessCheckResult.Deny("Unknown badge.")
                : AccessCheckResult.Allow("User" + (int)level, level, "TEST", AccessOrganization.CM, uid));
        }
    }

    internal sealed class FakeSession : IAppSession
    {
        public bool IsLoggedIn { get { return true; } }
        public string UserName { get { return "Tester"; } }
        public AccessLevel Level { get; set; } = AccessLevel.Level3;
        public string Function { get { return "TEST"; } }
        public AccessOrganization Organization { get { return AccessOrganization.CM; } }
        public string CardUid { get { return ""; } }
        public bool IsVerified { get { return true; } }
        public DateTime LoginTime { get { return DateTime.Now; } }
        public string Role { get { return ""; } }
        public event PropertyChangedEventHandler PropertyChanged { add { } remove { } }
        public void Login(AccessCheckResult granted) { }
        public void CompleteVerification(string n, string u) { }
        public void Logout() { }
    }

    internal sealed class FakeHashKeys : IHashKeyService
    {
        public MesResult Check = new MesResult { Reached = true, Ok = true, Message = "OK" };
        public int Checks;
        public IReadOnlyList<HashKeyDefinition> Definitions { get { return new HashKeyDefinition[0]; } }
        public IReadOnlyDictionary<string, string> Paths { get { return new Dictionary<string, string>(); } }
        public IReadOnlyList<HashKeyReading> Latest { get { return new HashKeyReading[0]; } }
        public bool SavePaths(IDictionary<string, string> p, out string e) { e = null; return true; }
        public IReadOnlyList<HashKeyReading> ReadAll() { return Latest; }
        public bool ExportCsv(string p, out string e) { e = null; return true; }
        public Task<MesResult> UploadToMesAsync(string a) { return Task.FromResult(Check); }
        public Task<MesResult> CheckWithMesAsync() { Interlocked.Increment(ref Checks); return Task.FromResult(Check); }
        public event EventHandler PathsChanged { add { } remove { } }
    }

    // ---------- the HMI's HIVE part, put together as App.xaml.cs does, on a folder of its own ----------

    internal sealed class Rig : IDisposable
    {
        public const string Badge1 = "1111111111", Badge2 = "2222222222", Badge3 = "3333333333";

        public readonly string Folder = Path.Combine(Path.GetTempPath(), "NovaHiveTests", Guid.NewGuid().ToString("N"));
        public Gateway Gateway = new Gateway();
        public readonly FakeMes Mes = new FakeMes();
        public readonly FakeSession Session = new FakeSession();
        public readonly FakeHashKeys HashKeys = new FakeHashKeys();
        public List<HashKeyReading> KeyFiles = new List<HashKeyReading>
        {
            new HashKeyReading { Key = "MS_SHA1", FilePath = "a", Value = "56E2FA3E5CE3814DAF725B3FEBF3B816DCC3CCEA" },
            new HashKeyReading { Key = "CD_SHA1", FilePath = "b", Value = "2C37BD2E87A2674F8C263863B7A7053F7F7BB624" },
        };
        /// <summary>The valve controllers of the two gantries; null = the PLC does not give their SN.</summary>
        public Func<int, string> ReadValveSerial
        {
            get { return _readValveSerial; }
            set { _readValveSerial = value; if (Procedures != null) Procedures.ReadValveSerial = value; }
        }

        private Func<int, string> _readValveSerial;
        public JsonConsumableStore Store;
        public HiveService Hive;
        public PlannedDowntimeProcedures Procedures;
        public HiveStatePrompt Prompt;
        public AlarmMonitor Alarms;
        private AlarmPopupHost _popup;
        private readonly List<PlcAlarm> _active = new List<PlcAlarm>();
        private readonly List<IDisposable> _extra = new List<IDisposable>();

        public Rig()
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllLines(Path.Combine(Folder, "codes.csv"), new[]
            {
                "PlcCode,HiveCode,ErrorMessage,ErrorDetail,Severity,StopsMachine,PlcErrorType",
                "E1,M03CVSO-01,Motion Error,Conveyor stopper1 back timeout,error,yes",
                "E2,C01CVSO-01,Cylinder Error,Second alarm,error,yes",
                "W1,S99OOOO-01,Sensor Error,Only a warning,warning,no",
            });
            Build();
        }

        private void Build()
        {
            var settings = new HiveSettings
            {
                Enabled = true,
                GatewayUrl = Gateway.Url,
                MachineType = "disp_ab",
                SoftwareVersion = "TEL_1.0.0.0_261227_POR",
                MainSoftwareHash = "56E2FA3E5CE3814DAF725B3FEBF3B816DCC3CCEA",
                ReadHashKeys = () => KeyFiles,
                // D-SCUD, with the module numbers of Data\PlcSymbols.json.
                MachineFamily = SequenceMachineFamily.DScud,
                Sequences = DfmSequenceCatalog.ForMachine(SequenceMachineFamily.DScud)
                    .Where(e => e.Role != SequenceComponentRole.OverallMachine)
                    .Select(e => new HiveSequence(e, e.SequenceId == "21" ? new[] { 11 } : e.SequenceId == "22" ? new[] { 12 } : new int[0])).ToList(),
                IsMultiSequence = true,
                LogFolder = Path.Combine(Folder, "log"),
                StateFile = Path.Combine(Folder, "LatestHiveState.ini"),
                PendingFile = Path.Combine(Folder, "HivePending.json"),
                ErrorCodeFile = Path.Combine(Folder, "codes.csv"),
                MachineStateSymbol = "GVL_Module.eStationState",
                UnitEnteredSymbol = "Scanning_Dry.i",
                UnitEnteredIsCounter = true,
                UnitTimeout = TimeSpan.FromSeconds(2),
            };
            var plc = new NoPlc();
            Alarms = new AlarmMonitor(new PlcAlarmReader(plc), null);
            Store = new JsonConsumableStore(Folder);
            Hive = new HiveService(settings, Alarms, new PlcSubscriptions(plc));
            Procedures = new PlannedDowntimeProcedures(new FakeAccess(), Store, Mes, Hive);
            Procedures.ReadValveSerial = ReadValveSerial;
            Prompt = Ui.Get(() => new HiveStatePrompt(Hive, new FakeAccess(), Procedures, Session, new DfmManualDowntimeProvider()));
            Hive.Start();
        }

        public void WithPopup()
        {
            _popup = Ui.Get(() => new AlarmPopupHost(Hive, null, new FakeAccess()));
            _popup.Start();
        }

        public T Add<T>(T extra) where T : IDisposable { _extra.Add(extra); return extra; }

        /// <summary>The HMI is closed and started again on the same files.</summary>
        public void Restart() { Close(); Build(); }

        private void Close()
        {
            foreach (IDisposable extra in _extra) extra.Dispose();
            _extra.Clear();
            if (_popup != null) { _popup.Stop(); _popup = null; }
            Prompt.Dispose();
            Hive.Dispose();
        }

        public void Dispose()
        {
            Close();
            Gateway.Dispose();
            try { Directory.Delete(Folder, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }

        // ---------- what the PLC does ----------

        public void Plc(PlcMachineState state) { Call(Hive, "OnMachineStateChanged", null, state); }

        public void AlarmOn(string code, short level = 2, short module = 0)
        {
            _active.Add(new PlcAlarm { StationName = "ST", ComponentName = "DEV", ErrorCode = code, ErrorType = "TYPE", ErrorDescription = "text", Level = level, ModuleNo = module });
            Call(Alarms, "CheckAlarms", new PlcAlarmList(_active.ToList(), DateTime.Now));
        }

        /// <summary>The PLC's flag that takes a sequence (21, 22) out of production.</summary>
        public void TakeOut(string sequence, bool taken) { Call(Hive, "OnSequenceDisabled", sequence, taken); }

        public void AlarmsOff()
        {
            _active.Clear();
            Call(Alarms, "CheckAlarms", new PlcAlarmList(new List<PlcAlarm>(), DateTime.Now));
        }

        public void Running() { Plc(PlcMachineState.AutoRunning); Hive.UnitEntered(); Flush(); }

        public HiveUnitData Unit(string sn)
        {
            return new HiveUnitData { UnitSn = sn, Pass = true, InputTime = DateTime.Now.AddSeconds(-5), OutputTime = DateTime.Now };
        }

        // ---------- what HIVE received ----------

        /// <summary>Sends what waits now instead of at the client's next 2 second tick.</summary>
        public void Flush()
        {
            object client = Field(Hive, "_client");
            var queue = (System.Collections.ICollection)Field(client, "_queue");
            for (int i = 0; i < 100 && queue.Count > 0; i++)
            {
                Call(client, "OnTimer", (object)null);
                if (Gateway.StateStatus != 200) return;
                Thread.Sleep(10);
            }
        }

        /// <summary>The machine_state payloads of the machine as a whole (sequence 0), oldest first.</summary>
        public List<JObject> States() { return States(0); }

        public List<JObject> States(int sequence)
        {
            Flush();
            return Gateway.Of("machinestate").Select(r => r.Body).Where(b => (int)b["data"]["sequence"] == sequence).ToList();
        }

        public JObject Last() { return States().LastOrDefault() ?? throw new TestError("HIVE received no machine_state"); }

        // ---------- the operator's steps ----------

        public HiveStateDialog OpenChip() { Ui.Post(Prompt.ShowStateChange); return Ui.Wait<HiveStateDialog>(); }

        public PlannedDowntimeDialog OpenPlanned()
        {
            HiveStateDialog states = OpenChip();
            Ui.Click(states, "PlannedButton");
            return Ui.Wait<PlannedDowntimeDialog>();
        }

        public static Dictionary<string, string> Options(PlannedDowntimeDialog list)
        {
            return Ui.Get(() => Ui.All<RadioButton>(list).Where(r => r.Tag is PlannedDowntimeOption)
                .ToDictionary(r => ((PlannedDowntimeOption)r.Tag).Reason.Code, r => r.IsEnabled ? null : ((PlannedDowntimeOption)r.Tag).BlockedBecause));
        }

        public static void Select(PlannedDowntimeDialog list, string code, string details = null)
        {
            RadioButton button = Ui.Get(() => Ui.All<RadioButton>(list).FirstOrDefault(r => (r.Tag as PlannedDowntimeOption)?.Reason.Code == code));
            if (button == null)
                throw new TestError(code + " is not in the list");
            if (!Ui.Get(() => button.IsEnabled))
                throw new TestError(code + " cannot be chosen: " + Ui.Get(() => ((PlannedDowntimeOption)button.Tag).BlockedBecause));
            Ui.Do(() => { button.IsChecked = true; if (details != null) ((TextBox)Ui.Named(list, "DetailsBox")).Text = details; });
            Ui.Settle();
        }

        /// <summary>Chip, Planned downtime, the code, OK.</summary>
        public void Choose(string code, string details = null)
        {
            PlannedDowntimeDialog list = OpenPlanned();
            Select(list, code, details);
            Ui.Click(list, "OkButton");
            Ui.WaitClosed(list);
        }

        public static void Swipe(string badge = Badge2)
        {
            OperatorDialog dialog = Ui.Wait<OperatorDialog>();
            Ui.Scan((TextBox)Ui.Get(() => Ui.Named(dialog, "OperatorBox")), badge);
            Ui.Click(dialog, "OkButton");
            Ui.WaitClosed(dialog);
        }

        public static void Pick(int index)
        {
            ChoiceDialog dialog = Ui.Wait<ChoiceDialog>();
            Ui.Do(() => ((StackPanel)Ui.Named(dialog, "Options")).Children.OfType<RadioButton>().ElementAt(index).IsChecked = true);
            Ui.Click(dialog, "OkButton");
            Ui.WaitClosed(dialog);
        }

        /// <summary>A code without a procedure of its own, by the real dialogs.</summary>
        public void Enter(string code, string details = null) { Choose(code, details); Swipe(); }

        public void GoRunning(string badge = Badge2)
        {
            Ui.Click(OpenChip(), "RunningButton");
            Swipe(badge);
        }

        /// <summary>PD-11 or PD-13 with the analysis (0 CPK, 1 GRR, 2 SCS).</summary>
        public void EnterAudit(string code, int analysis, int type = 0)
        {
            Choose(code);
            if (code == "PD-13") Pick(type);
            Pick(analysis);
            Swipe();
            if (!Ui.Until(() => Hive.Audit != null, 3000)) throw new TestError("no audit run was started");
        }

        /// <summary>PD-14 with a Level 3 badge and a test SN.</summary>
        public void EnterPose()
        {
            Choose("PD-14");
            Pick(0);
            ProcedureDialog dialog = Ui.Wait<ProcedureDialog>();
            Ui.Scan(Ui.Row<TextBox>(dialog, "Operator:"), Badge3);
            Ui.Scan(Ui.Row<TextBox>(dialog, "Scanning SN:"), "TESTSN0001");
            Ui.Click(dialog, "OkButton");
            Ui.WaitClosed(dialog);
            if (!Ui.Until(() => Hive.Audit != null, 3000)) throw new TestError("no audit run was started");
        }

        public ProcedureDialog OpenGlue(string badge, string sn)
        {
            Choose("PD-02");
            ProcedureDialog dialog = Ui.Wait<ProcedureDialog>();
            if (badge != null) Ui.Scan(Ui.Row<TextBox>(dialog, "Operator:"), badge);
            if (sn != null) Ui.Scan(Ui.Row<TextBox>(dialog, "New Front glue SN:"), sn);
            return dialog;
        }

        public void EnterGlue()
        {
            ProcedureDialog dialog = OpenGlue(Badge2, "GLUE1234567890");
            Ui.Click(dialog, "OkButton");
            Ui.WaitClosed(dialog);
        }

        public void SetGantry(string name, Action<GantryConsumables> change)
        {
            GantryConsumables gantry = Gantry(name);
            change(gantry);
            string error;
            if (!Store.SaveGantry(gantry, out error)) throw new TestError(error);
        }

        public GantryConsumables Gantry(string name) { return Store.Gantries.First(g => g.Gantry == name); }

        // ---------- private members of the application: only to stand in for the PLC and the timer ----------

        private static object Call(object target, string method, params object[] arguments)
        {
            MethodInfo found = target.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (found == null) throw new TestError(target.GetType().Name + "." + method + " no longer exists: update the test");
            return found.Invoke(target, arguments ?? new object[] { null });
        }

        private static object Field(object target, string name)
        {
            return target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(target);
        }
    }
}
