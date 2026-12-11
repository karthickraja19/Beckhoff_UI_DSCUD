using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Nova.ViewModels.Pages.Recipe;

namespace Nova.Wpf.App.Views.Pages.Recipe
{
    public partial class GantryRecipeView : UserControl
    {
        public GantryRecipeView()
        {
            InitializeComponent();
        }

        private GantryRecipeViewModel Vm => DataContext as GantryRecipeViewModel;

        /// <summary>
        /// Sizes the row of servo names to the columns under it. They stretch with the window, so
        /// their widths are only known once the table is laid out.
        /// </summary>
        private void RecipeGrid_LayoutUpdated(object sender, EventArgs e)
        {
            if (RecipeGrid.Columns.Count == 0)
            {
                SetWidth(NameHeader, 0);
                return;
            }

            SetWidth(NameHeader, RecipeGrid.Columns[0].ActualWidth);

            // After the name column, four columns per servo.
            for (int group = 0; group < AxisHeader.Items.Count; group++)
            {
                int first = 1 + group * 4;
                if (first + 4 > RecipeGrid.Columns.Count)
                    break;

                if (AxisHeader.ItemContainerGenerator.ContainerFromIndex(group) is FrameworkElement cell)
                    SetWidth(cell, RecipeGrid.Columns.Skip(first).Take(4).Sum(column => column.ActualWidth));
            }
        }

        private static void SetWidth(FrameworkElement element, double width)
        {
            // Only a changed width: setting it starts another layout pass, which comes back here.
            if (double.IsNaN(element.Width) || Math.Abs(element.Width - width) > 0.1)
                element.Width = width;
        }

        /// <summary>The servo names scroll sideways with the columns.</summary>
        private void RecipeGrid_ScrollChanged(object sender, ScrollChangedEventArgs e)
        {
            // Only the table's own scroll viewer: each cell's TextBox has one too.
            if (e.OriginalSource is ScrollViewer viewer && ReferenceEquals(viewer.TemplatedParent, sender))
                HeaderScroll.ScrollToHorizontalOffset(e.HorizontalOffset);
        }

        private void JogXPositive_PreviewMouseDown(object sender, MouseButtonEventArgs e)
            => Vm?.JogXPositiveCommand.Execute(null);

        private void JogXNegative_PreviewMouseDown(object sender, MouseButtonEventArgs e)
            => Vm?.JogXNegativeCommand.Execute(null);

        private void JogYPositive_PreviewMouseDown(object sender, MouseButtonEventArgs e)
            => Vm?.JogYPositiveCommand.Execute(null);

        private void JogYNegative_PreviewMouseDown(object sender, MouseButtonEventArgs e)
            => Vm?.JogYNegativeCommand.Execute(null);

        private void JogZPositive_PreviewMouseDown(object sender, MouseButtonEventArgs e)
            => Vm?.JogZPositiveCommand.Execute(null);

        private void JogZNegative_PreviewMouseDown(object sender, MouseButtonEventArgs e)
            => Vm?.JogZNegativeCommand.Execute(null);

        private void JogRotateCw_PreviewMouseDown(object sender, MouseButtonEventArgs e)
            => Vm?.JogRotateCwCommand.Execute(null);

        private void JogRotateCcw_PreviewMouseDown(object sender, MouseButtonEventArgs e)
            => Vm?.JogRotateCcwCommand.Execute(null);

        private void Jog_PreviewMouseUp(object sender, MouseButtonEventArgs e)
            => Vm?.StopJogCommand.Execute(null);

        private void Jog_MouseLeave(object sender, MouseEventArgs e)
            => Vm?.StopJogCommand.Execute(null);
    }
}
