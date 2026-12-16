namespace Teal.Library.Contracts
{
    /// <summary>
    /// One I/O stepper (conveyor style): the PLC's FB_StepperSD with config.baxisstepper FALSE,
    /// run forward or in reverse at its own speed until it is stopped. It has no on or off.
    /// It has no encoder, so it reports only whether it runs and whether it is in error. A
    /// stepper driven as an NC axis is a servo (Data\Servos.json), not one of these.
    /// </summary>
    public interface IStepper
    {
        string Name { get; }
        string EnumName { get; }

        /// <summary>Index of the stepper in the PLC's stepper array, from 1.</summary>
        int Id { get; }

        bool Error { set; get; }
        bool Running { set; get; }

        /// <summary>Runs forward until <see cref="Stop"/>.</summary>
        void Forward();

        /// <summary>Runs in reverse until <see cref="Stop"/>.</summary>
        void Reverse();

        void Stop();
        void Reset();
    }
}
