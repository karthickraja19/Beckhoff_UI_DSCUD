namespace Teal.Library.Contracts.Models
{
    public class CardProperties
    {
        public string ConnectionId { get; set; }
        public string DBName { get; set; }
        public int PortNo { get; set; }
        public string ServoDUTName { get; set; }
        public string StepperDUTName { get; set; }

        /// <summary>
        /// The PLC's FB_Stepper_EL7062_Mapping instance for the EL7062 axis steppers, for
        /// example stepperEL7062call (MAIN.stepperEL7062call.StepperData[Id]). Empty = the card has none.
        /// </summary>
        public string AxisStepperDUTName { get; set; }
        public string VacuumDUTName { get; set; }
        public string CylinderDUTName { get; set; }

        /// <summary>
        /// How many digital inputs the card reads, from the first element of
        /// <see cref="InputArray"/>. 0 = as many as the PLC declares. More than the PLC
        /// declares is cut to its size.
        /// </summary>
        public int InputCount { get; set; }

        /// <summary>As <see cref="InputCount"/>, for <see cref="OutputArray"/>.</summary>
        public int OutputCount { get; set; }

        /// <summary>
        /// The PLC's ARRAY OF BOOL holding every digital input, for example
        /// GVL_Inputs.Inputs. Empty = GVL_Inputs.Inputs, the standard blocks' name.
        /// </summary>
        public string InputArray { get; set; }

        /// <summary>
        /// The PLC's ARRAY OF BOOL holding every digital output, for example
        /// GVL_Outputs.Outputs. Empty = GVL_Outputs.Outputs, the standard blocks' name.
        /// </summary>
        public string OutputArray { get; set; }

        /// <summary>
        /// The first index of both arrays (1 for ARRAY[1..n], the standard blocks'
        /// declaration). Input and output bit 0 is that element.
        /// </summary>
        public int IOFirstIndex { get; set; } = 1;
    }
}
