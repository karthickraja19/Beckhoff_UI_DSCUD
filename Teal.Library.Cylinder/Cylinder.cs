using System;
using System.Collections.Generic;
using Teal.Library.Contracts;
using Teal.Library.Log;
using Teal.Library.Twincat;

namespace Teal.Library.Cylinder
{
    /// <summary>
    /// A cylinder run by the PLC's FB_CylinderSD. The card's {DBName}.{CylinderDUTName} is the
    /// PLC's FB_CylinderMapping instance (MAIN.cylindercall), which holds every cylinder's
    /// typeCylFB in CylinderData[Id]. Extend is the PLC's work side, retract its home side.
    /// The PLC only takes HMI commands while the cylinder's module is in MANUAL.
    /// </summary>
    public class Cylinder : ICylinder
    {
        // Member name inside the PLC's FB_CylinderMapping.
        private const string DataArray = "CylinderData";

        //PLC communicated Variable
        private string _extendRequest = "";
        private string _retractRequest = "";
        private string _isExtendedSense = "";
        private string _isRetractedSense = "";
        private string _isSafeToExtendSense = "";
        private string _isSafeToRetractSense = "";

        private string _name;
        private string _enumName;
        private string _extendValveName;
        private string _retractValveName;
        private List<string> _extendSenses;
        private List<string> _retractSenses;
        private TwincatCard _card;
        private bool _isRetracted;
        private bool _isExtended;
        private bool _isSafeToExtend;
        private bool _isSafeToRetract;

        /// <summary>
        /// Creates the cylinder from its properties.
        /// </summary>
        public Cylinder(TwincatCard card, CylinderProperties properties)
        {
            if (properties == null)
                throw new ArgumentNullException(nameof(properties));
            _card = card;
            _name = properties.Name;
            _enumName = properties.EnumName;
            _extendValveName = properties.ExtendOutput;
            _retractValveName = properties.RetractOutput;
            _extendSenses = properties.ExtendSenses;
            _retractSenses = properties.RetractSenses;
            Id = properties.Id;

            string instance = card?.InstancePath(card.CylinderDUTName);
            if (instance == null)
                return;

            string data = instance + "." + DataArray + "[" + Id + "].";
            _extendRequest = data + "hmicmd.work";
            _retractRequest = data + "hmicmd.home";
            _isExtendedSense = data + "in.sensWorkFB";
            _isRetractedSense = data + "in.sensHomeFB";
            _isSafeToExtendSense = data + "status.safeToWork";
            _isSafeToRetractSense = data + "status.safeToHome";
            HmiDisplaySymbol = data + "in";
        }

        /// <summary>Index of the cylinder in the PLC's CylinderData array.</summary>
        public int Id { get; }

        /// <summary>
        /// Full PLC symbol of the struct holding the cylinder's live sensors and interlocks
        /// (typeCylFBIn), for example MAIN.cylindercall.CylinderData[1].in. Null when the card
        /// names no CylinderDUTName.
        /// </summary>
        public string HmiDisplaySymbol { get; }

        public string Name
        {
            get { return _name; }
        }
        public string EnumName
        {
            get { return _enumName; }
        }

        public string ExtendName
        {
            get { return _extendValveName; }
        }

        public string RetractName
        {
            get { return _retractValveName; }
        }

        public List<string> ExtendSenses
        {
            get { return _extendSenses; }
        }

        public List<string> RetractSenses
        {
            get { return _retractSenses; }
        }
        public bool IsExtended
        {
            set
            {
                _isExtended = value;
            }
            get
            {
                return _isExtended;
            }
        }
        public bool IsRetracted
        {
            set
            {
                _isRetracted = value;
            }
            get
            {
                return _isRetracted;
            }
        }
        public bool IsSafeToExtend
        {
            set
            {
                _isSafeToExtend = value;
            }
            get
            {
                return _isSafeToExtend;
            }
        }
        public bool IsSafeToRetract
        {
            set
            {
                _isSafeToRetract = value;
            }
            get
            {
                return _isSafeToRetract;
            }
        }

        /// <summary>
        /// Asks the PLC to extend the cylinder.
        /// </summary>
        public void Extend()
        {
            try
            {
                WriteCommand(_extendRequest, true, nameof(Extend));
            }
            catch (Exception ex)
            {
                Logger.WriteLog(LogType.Error, "Cylinder", "Extend", ex.Message, ex.ToString());
            }
        }

        /// <summary>
        /// Asks the PLC to retract the cylinder.
        /// </summary>
        public void Retract()
        {

            try
            {
                WriteCommand(_retractRequest, true, nameof(Retract));
            }
            catch (Exception ex)
            {
                Logger.WriteLog(LogType.Error, "Cylinder", "Retract", ex.Message, ex.ToString());
            }
        }

        /// <summary>
        /// Withdraws both HMI requests (hmicmd.work and hmicmd.home FALSE). The PLC's
        /// typeCylFBHmiCmd has no stop: a move FB_CylinderSD has already taken runs on, and
        /// the valves stay where it holds them. True when both writes went through.
        /// </summary>
        public bool Stop()
        {
            try
            {
                if (_card == null || string.IsNullOrEmpty(_extendRequest))
                {
                    Logger.WriteLog(LogType.Error, nameof(Cylinder), nameof(Stop), "WriteFailed", Name + ": the card names no CylinderDUTName.");
                    return false;
                }

                bool work = _card.WriteNoVerify<bool>(_extendRequest, false);
                bool home = _card.WriteNoVerify<bool>(_retractRequest, false);
                if (!(work && home))
                    Logger.WriteLog(LogType.Error, nameof(Cylinder), nameof(Stop), "WriteFailed", "Failed to execute Stop.");
                return work && home;
            }
            catch (Exception ex)
            {
                Logger.WriteLog(LogType.Error, nameof(Cylinder), nameof(Stop), "Exception", ex.ToString());
                return false;
            }
        }

        /// <summary>
        /// Reads the cylinder's sensors from the PLC and updates IsExtended, IsRetracted,
        /// IsSafeToExtend and IsSafeToRetract.
        /// </summary>
        public void UpdateCylinderProperties()
        {
            try
            {
                IsExtended = _card.Read<bool>(_isExtendedSense);
                IsRetracted = _card.Read<bool>(_isRetractedSense);
                IsSafeToExtend = _card.Read<bool>(_isSafeToExtendSense);
                IsSafeToRetract = _card.Read<bool>(_isSafeToRetractSense);
            }
            catch (Exception ex)
            {
                Logger.WriteLog(LogType.Error, "Cylinder", "UpdateCylinderProperties", "ExceptionError", ex.Message);
            }
        }

        /// <summary>
        /// Writes a request bit to the PLC and logs whether the write worked. The PLC runs
        /// the actual move and clears the bit once it has taken it, so it is not read back.
        /// </summary>
        private void WriteCommand(string plcVariable, bool value, string method)
        {
            try
            {
                if (_card == null || string.IsNullOrEmpty(plcVariable) || !_card.WriteNoVerify<bool>(plcVariable, value))
                {
                    Logger.WriteLog(
                        LogType.Error,
                        nameof(Cylinder),
                        method,
                        "WriteFailed",
                        $"Failed to execute {method}.");
                    return;
                }

                Logger.WriteLog(
                    LogType.Info,
                    nameof(Cylinder),
                    method,
                    "Success",
                    $"{method} executed successfully.");
            }
            catch (Exception ex)
            {
                Logger.WriteLog(
                    LogType.Error,
                    nameof(Cylinder),
                    method,
                    "Exception",
                    ex.ToString());
            }
        }
    }
}
