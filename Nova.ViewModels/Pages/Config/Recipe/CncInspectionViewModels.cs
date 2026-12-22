using Nova.Abstractions.Data.Models;
using Nova.Abstractions.Hardware;
using Nova.Abstractions.Machine.Interfaces;
using Nova.Abstractions.Services;

namespace Nova.ViewModels.Pages.Recipe
{
    /// <summary>The CNC tab's "Pre-Inspection" view: X2 / Z2 jog, teach and positions.</summary>
    public sealed class CncPreInspectionViewModel : CNCRecipeViewModel
    {
        public CncPreInspectionViewModel(
            IRecipeService recipeService,
            IDialogService dialogService,
            IAxisService axisService,
            IAxisMonitorService axisMonitor,
            IPlcRecipeService plcRecipeService,
            IMachineOrchestrator orchestrator,
            ICncAxisProvider cncAxes = null,
            ICncHmiLauncher cncHmi = null,
            IRmsSyncService rms = null)
            : base(CncInspectionStage.PreInspection, recipeService, dialogService, axisService, axisMonitor, plcRecipeService, orchestrator, cncAxes, cncHmi, rms)
        {
        }
    }

    /// <summary>The CNC tab's "Post-Inspection" view: X2 / Z2 jog, teach and positions.</summary>
    public sealed class CncPostInspectionViewModel : CNCRecipeViewModel
    {
        public CncPostInspectionViewModel(
            IRecipeService recipeService,
            IDialogService dialogService,
            IAxisService axisService,
            IAxisMonitorService axisMonitor,
            IPlcRecipeService plcRecipeService,
            IMachineOrchestrator orchestrator,
            ICncAxisProvider cncAxes = null,
            ICncHmiLauncher cncHmi = null,
            IRmsSyncService rms = null)
            : base(CncInspectionStage.PostInspection, recipeService, dialogService, axisService, axisMonitor, plcRecipeService, orchestrator, cncAxes, cncHmi, rms)
        {
        }
    }
}
