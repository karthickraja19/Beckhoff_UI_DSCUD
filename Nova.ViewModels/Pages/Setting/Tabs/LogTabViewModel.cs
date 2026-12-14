namespace Nova.ViewModels.Pages.Audio
{
    /// <summary>
    /// The Setting page's Log tab, the last one: the Homing and reset buttons, the running
    /// log and the alarms standing now. The buttons' commands are the Manual tab's.
    /// </summary>
    /// <remarks>
    /// Unlike the Manual and CNC tabs it does not put the machine into manual mode: opening
    /// it changes nothing on the machine or on the indicator bar.
    /// </remarks>
    public class LogTabViewModel : SettingsTabBase
    {
        public override string Title => "Log";

        /// <summary>What the tab shows. Null on a build with no manual screens.</summary>
        public LogContentViewModel Content { get; }

        public LogTabViewModel(LogContentViewModel content = null)
        {
            Content = content;
        }
    }
}
