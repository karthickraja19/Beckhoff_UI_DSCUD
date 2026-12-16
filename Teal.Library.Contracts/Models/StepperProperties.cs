namespace Teal.Library.Contracts
{
    /// <summary>
    /// A stepper's properties. An I/O stepper runs at the speed its drive is set to, so there is
    /// no pulse, velocity or ramp to give it; an axis stepper (<see cref="IsAxisEnabled"/>) takes
    /// its velocity and ramps from the PLC's own parameters.
    /// </summary>
    public class StepperProperties
    {
        public string Name { get; set; }
        public string EnumName { get; set; }

        /// <summary>Index of the stepper in the PLC's stepper array (stepperdata[Id]), from 1.</summary>
        public int Id { get; set; }

        /// <summary>
        /// True = an EL7062 axis stepper (the PLC's FB_Stepper_EL7062_Mapping, card property
        /// AxisStepperDUTName), whose <see cref="Id"/> is its index in that block's StepperData;
        /// false = an I/O stepper in the StepperDUTName block.
        /// </summary>
        public bool IsAxisEnabled { get; set; }
    }
}
