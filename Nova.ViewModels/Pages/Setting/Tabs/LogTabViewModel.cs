using Nova.Abstractions.Machine.Interfaces;

namespace Nova.ViewModels.Pages.Audio
{
    /// <summary>
    /// The Setting page's Log tab, the last one: the Homing and reset buttons, the running
    /// log and the alarms standing now. The buttons' commands are the Manual tab's.
    /// </summary>
    /// <remarks>
    /// The machine is in manual mode while this tab is on screen, as on the Manual tab:
    /// homing is started from here, and letting go of manual mode would stop it.
    /// </remarks>
    public class LogTabViewModel : SettingsTabBase
    {
        private readonly IMachineOrchestrator _orchestrator;
        private bool _isShown;

        public override string Title => "Log";

        /// <summary>What the tab shows. Null on a build with no manual screens.</summary>
        public LogContentViewModel Content { get; }

        public LogTabViewModel(LogContentViewModel content = null, IMachineOrchestrator orchestrator = null)
        {
            Content = content;
            _orchestrator = orchestrator;
        }

        public override void OnShown()
        {
            if (_isShown)
                return;

            _isShown = true;
            _orchestrator?.SetManualMode(true);
        }

        public override void OnHidden()
        {
            if (!_isShown)
                return;

            _isShown = false;
            _orchestrator?.SetManualMode(false);
        }
    }
}
