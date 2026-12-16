using System;
using Teal.Library.Contracts;
using Teal.Library.Log;
using Teal.Library.Twincat;

namespace Teal.Library.Vacuum
{
    /// <summary>
    /// A vacuum run by the PLC's FB_VacuumSD. The card's {DBName}.{VacuumDUTName} is the PLC's
    /// FB_VacuumMapping instance (MAIN.vaccumcall), which holds every vacuum's typeVacFB in
    /// vacuumdata[Id] and runs it with vacuum[Id]. The PLC takes the HMI commands
    /// (hmicmd.vacuum, hmicmd.blow) only while the vacuum's module is in MANUAL, and clears
    /// each one as it takes it; a scan with no command pending turns vacuum and blow off.
    /// </summary>
    public class Vacuum : IVacuum
    {
        // Member name inside the PLC's FB_VacuumMapping.
        private const string DataArray = "vacuumdata";

        #region PLC variables
        // PLC symbols exposed for the vacuum component.
        // The sensor is read by C# for status/display purposes.
        // Valve outputs are owned and controlled by the PLC; this class does not write
        // directly to the valve outputs.
        private string _vacuumSense = "";
        private string _vacuumOutput = "";
        private string _blowOutput = "";

        // The PLC's HMI commands, under vacuumdata[Id].hmicmd.
        private string _vacuumCmd = "";
        private string _blowCmd = "";

        // The vacuum sensor FB_VacuumSD reads - whether vacuum was actually achieved.
        private string _vacuumFeedbackVar = "";
        #endregion

        private TwincatCard _card;
        private string _name;
        private string _enumName;
        private bool _isVacuum;

        /// <summary>
        /// Creates the vacuum from its properties.
        /// </summary>
        public Vacuum(TwincatCard twincatCard, VacuumProperties vacuumProperties)
        {
            if (vacuumProperties == null)
                throw new ArgumentNullException(nameof(vacuumProperties));

            _card = twincatCard;
            _name = vacuumProperties.Name;
            _enumName = vacuumProperties.EnumName;
            _vacuumSense = vacuumProperties.VacuumSense;
            _vacuumOutput = vacuumProperties.VacuumOutput;
            _blowOutput = vacuumProperties.BlowOutput;
            Id = vacuumProperties.Id;

            string instance = twincatCard?.InstancePath(twincatCard.VacuumDUTName);
            if (instance == null)
                return;

            HmiDisplaySymbol = instance + "." + DataArray + "[" + Id + "]";
            string data = HmiDisplaySymbol + ".";
            _vacuumCmd = data + "hmicmd.vacuum";
            _blowCmd = data + "hmicmd.blow";
            _vacuumFeedbackVar = data + "in.vacuumFeedbackSen";
        }

        /// <summary>Index of the vacuum in the PLC's vacuumdata array.</summary>
        public int Id { get; }

        /// <summary>
        /// Full PLC symbol of the vacuum's typeVacFB, for example MAIN.vaccumcall.vacuumdata[1]:
        /// the PLC has no smaller struct holding both its sensor (in) and what it made of the
        /// command (status). Null when the card names no VacuumDUTName.
        /// </summary>
        public string HmiDisplaySymbol { get; }
        public string Name { get { return _name; } }
        public string EnumName { get { return _enumName; } }
        public string VacuumSense { get { return _vacuumSense; } }
        public string VacuumOutput { get { return _vacuumOutput; } }
        public string BlowOutput { get { return _blowOutput; } }

        public bool IsVacuumOn
        {
            get { return _isVacuum; }
            set { _isVacuum = value; }
        }

        /// <summary>
        /// Reads one PLC bit. Returns false if the PLC symbol is not set yet or the read fails.
        /// </summary>
        private bool ReadFlag(string variable, string action)
        {
            try
            {
                if (string.IsNullOrEmpty(variable) || _card == null)
                {
                    return false;
                }
                return _card.Read<bool>(variable);
            }
            catch (Exception ex)
            {
                Logger.WriteLog(LogType.Error, "Vacuum", action, "ExceptionError", ex.Message);
                return false;
            }
        }

        /// <summary>
        /// Asks the PLC to turn the vacuum on (hmicmd.vacuum TRUE, which the PLC clears).
        /// </summary>
        public void VacuumOn()
        {
            Command(_vacuumCmd, true, "VacuumOn");
        }

        /// <summary>
        /// Asks the PLC to turn the blow-off on (hmicmd.blow TRUE, which the PLC clears).
        /// </summary>
        public void BlowOn()
        {
            Command(_blowCmd, true, "BlowOn");
        }

        /// <summary>
        /// The PLC has no off command: FB_VacuumSD turns vacuum and blow off on a scan with no
        /// command pending. So this withdraws any command it has not taken yet.
        /// </summary>
        public void Off()
        {
            Command(_vacuumCmd, false, "Off");
            Command(_blowCmd, false, "Off");
        }

        /// <summary>
        /// Writes one of the PLC's HMI commands, without reading it back: FB_VacuumSD clears
        /// hmicmd.vacuum / hmicmd.blow in the scan that takes them, so a read-back would report
        /// a command that worked as failed.
        /// </summary>
        private bool Command(string commandVariable, bool value, string action)
        {
            try
            {
                if (string.IsNullOrEmpty(commandVariable) || _card == null)
                {
                    Logger.WriteLog(LogType.Error, "Vacuum", action, "NotConfigured",
                        "Vacuum PLC command variable is not declared.");
                    return false;
                }

                if (!_card.WriteNoVerify<bool>(commandVariable, value))
                {
                    Logger.WriteLog(LogType.Error, "Vacuum", action, "WriteFailed",
                        $"Failed to execute {action}.");
                    return false;
                }
                return true;
            }
            catch (Exception ex)
            {
                // ADS communication faults are this layer's own concern. PLC-side vacuum
                // faults are logged and alarmed by the PLC and are not repeated here.
                Logger.WriteLog(LogType.Error, "Vacuum", action, "ExceptionError", ex.Message);
                return false;
            }
        }

        public void UpdateVacuumProperties()
        {
            try
            {
                _isVacuum = ReadFlag(_vacuumFeedbackVar, "VaccumFeedBack");
            }
            catch (Exception ex)
            {
                Logger.WriteLog(LogType.Error, "Vacuum", "UpdateVacuumProperties", "ExceptionError", ex.Message);
            }
        }
    }
}
