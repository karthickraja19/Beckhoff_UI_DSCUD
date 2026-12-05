using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Nova.ViewModels.Pages.Recipe;

namespace Nova.Wpf.App.Views.Pages.Recipe
{
    /// <summary>
    /// The CNC positions (Setting &gt; CNC &gt; Jog &amp; Teach). A jog key jogs while it is held:
    /// pressed starts the jog of the axis in its Tag, released, left or the pointer lost stops it.
    /// </summary>
    public partial class CNCRecipeView : UserControl
    {
        public CNCRecipeView()
        {
            InitializeComponent();
        }

        private CNCRecipeViewModel Vm => DataContext as CNCRecipeViewModel;

        private void JogPositive_PreviewMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Left)
                Vm?.JogPositiveCommand.Execute((sender as FrameworkElement)?.Tag as CncAxisItem);
        }

        private void JogNegative_PreviewMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Left)
                Vm?.JogNegativeCommand.Execute((sender as FrameworkElement)?.Tag as CncAxisItem);
        }

        private void Jog_PreviewMouseUp(object sender, MouseButtonEventArgs e)
            => Vm?.StopJogCommand.Execute(null);

        private void Jog_MouseLeave(object sender, MouseEventArgs e)
            => Vm?.StopJogCommand.Execute(null);
    }
}
