using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Nova.ViewModels.Pages.Audio;

namespace Nova.Wpf.App.Views.Pages.Audio
{
    /// <summary>
    /// Setting &gt; CNC. A jog key jogs while it is held: pressed starts the jog, released, left
    /// or the pointer lost (another window, a dialog) releases it - keys off, Cycle Stop, Reset.
    /// </summary>
    public partial class CncTabView : UserControl
    {
        public CncTabView()
        {
            InitializeComponent();
        }

        private CncChannelViewModel Channel => (DataContext as CncTabViewModel)?.Channel;

        private void JogPlus_PreviewMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Left && Channel != null)
                _ = Channel.JogPressAsync(true);
        }

        private void JogMinus_PreviewMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Left && Channel != null)
                _ = Channel.JogPressAsync(false);
        }

        private void Jog_Release(object sender, RoutedEventArgs e)
        {
            if (Channel != null)
                _ = Channel.JogReleaseAsync();
        }
    }
}
