using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;

namespace Nova.Hive
{
    /// <summary>
    /// Audio SW DFM v5.6 page 62 Manual Downtime wizard:
    /// Error Type -> Error Sub-type -> Component -> Sub-component -> Error Index (01-99) -> Optional Repair Action.
    /// Manual code entry is prohibited; the code and error detail are built from the selected DFM items.
    /// </summary>
    public partial class ManualDowntimeDialog : Window
    {
        private readonly IManualDowntimeReasonProvider _provider;
        private readonly bool _sixStepMode;

        private int _step;
        private DfmErrorType _errorType;
        private DfmErrorSubType _subType;
        private DfmComponent _component;
        private DfmSubComponent _subComponent;

        public ManualDowntimeDialog(IManualDowntimeReasonProvider provider)
        {
            InitializeComponent();
            _provider = provider ?? throw new ArgumentNullException(nameof(provider));
            _sixStepMode = provider.SupportsSixStepWizard;

            if (_sixStepMode)
            {
                InitializeSixStepMode();
            }
            else
            {
                SixStepPanel.Visibility = Visibility.Collapsed;
                LegacyPanel.Visibility = Visibility.Visible;
                HeaderTitle.Text = "Manual Downtime";
                OkButton.Content = "OK";

                IReadOnlyList<string> categories = provider.GetCategories();
                CategoryCombo.ItemsSource = categories;
                if (categories.Count > 0)
                    CategoryCombo.SelectedIndex = 0;
            }
        }

        public ManualDowntimeReasonEntry SelectedReason { get; private set; }

        public string Details => SelectedReason != null ? DetailsBox.Text.Trim() : string.Empty;

        public HiveError GeneratedError { get; private set; }

        private void InitializeSixStepMode()
        {
            var indices = new List<int>(99);
            for (int i = 1; i <= 99; i++)
                indices.Add(i);
            IndexCombo.ItemsSource = indices;
            IndexCombo.SelectedItem = 1;

            RepairCombo.ItemsSource = RepairAction.All;
            RepairCombo.SelectedIndex = 0;

            ShowStep(0);
        }

        private void ShowStep(int step)
        {
            _step = step;
            FinalStepPanel.Visibility = step == 4 ? Visibility.Visible : Visibility.Collapsed;
            StepOptionList.Visibility = step < 4 ? Visibility.Visible : Visibility.Collapsed;
            BackButton.Visibility = step > 0 ? Visibility.Visible : Visibility.Collapsed;
            OkButton.Content = step == 4 ? "Submit" : "Next >";

            switch (step)
            {
                case 0:
                    HeaderTitle.Text = "Select Error Type";
                    StepSubtitle.Text = "Step 1 of 5: Choose the Error Type category";
                    StepOptionList.ItemsSource = _provider.GetErrorTypes();
                    StepOptionList.SelectedItem = _errorType ?? (StepOptionList.Items.Count > 0 ? StepOptionList.Items[0] : null);
                    break;

                case 1:
                    HeaderTitle.Text = "Select Sub-type";
                    StepSubtitle.Text = "Step 2 of 5: Choose the " + (_errorType != null ? _errorType.ErrorMessage : string.Empty) + " sub-type";
                    IReadOnlyList<DfmErrorSubType> subTypes = _errorType != null ? _errorType.SubTypes : new DfmErrorSubType[0];
                    StepOptionList.ItemsSource = subTypes;
                    if (_subType == null || (_errorType != null && !_subType.Code.StartsWith(_errorType.Prefix, StringComparison.OrdinalIgnoreCase)))
                        _subType = subTypes.Count > 0 ? subTypes[0] : null;
                    StepOptionList.SelectedItem = _subType;
                    break;

                case 2:
                    HeaderTitle.Text = "Select Component";
                    StepSubtitle.Text = "Step 3 of 5: Choose the Component affected";
                    IReadOnlyList<DfmComponent> components = _provider.GetComponents();
                    StepOptionList.ItemsSource = components;
                    StepOptionList.SelectedItem = _component ?? (components.Count > 0 ? components[0] : null);
                    break;

                case 3:
                    HeaderTitle.Text = "Select Sub-component";
                    StepSubtitle.Text = "Step 4 of 5: Choose the Sub-component affected";
                    IReadOnlyList<DfmSubComponent> subComponents = _provider.GetSubComponents();
                    StepOptionList.ItemsSource = subComponents;
                    StepOptionList.SelectedItem = _subComponent ?? (subComponents.Count > 0 ? subComponents[0] : null);
                    break;

                case 4:
                    HeaderTitle.Text = "Error Index & Repair Action";
                    StepSubtitle.Text = "Step 5 of 5: Select Error Index (01-99) and optional Repair Action";
                    RefreshSixStepPreview();
                    break;
            }

            UpdateOk();
        }

        private void StepOptionList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!_sixStepMode)
                return;

            switch (_step)
            {
                case 0:
                    _errorType = StepOptionList.SelectedItem as DfmErrorType;
                    break;
                case 1:
                    _subType = StepOptionList.SelectedItem as DfmErrorSubType;
                    break;
                case 2:
                    _component = StepOptionList.SelectedItem as DfmComponent;
                    break;
                case 3:
                    _subComponent = StepOptionList.SelectedItem as DfmSubComponent;
                    break;
            }

            UpdateOk();
        }

        private void IndexOrRepair_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_sixStepMode && _step == 4)
            {
                RefreshSixStepPreview();
                UpdateOk();
            }
        }

        private void RefreshSixStepPreview()
        {
            int index = IndexCombo.SelectedItem is int value ? value : 1;
            var repair = RepairCombo.SelectedItem as RepairAction;
            GeneratedError = _provider.BuildSixStepError(_errorType, _subType, _component, _subComponent, index, repair);

            if (GeneratedError != null)
            {
                GeneratedCodeBox.Text = GeneratedError.Code;
                GeneratedDetailBox.Text = GeneratedError.Detail;
            }
            else
            {
                GeneratedCodeBox.Text = string.Empty;
                GeneratedDetailBox.Text = string.Empty;
            }
        }

        private void CategoryCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_sixStepMode)
                return;

            string category = CategoryCombo.SelectedItem as string;
            IReadOnlyList<ManualDowntimeReasonEntry> reasons = _provider.GetReasons(category);
            ReasonList.ItemsSource = reasons;
            ReasonList.SelectedIndex = reasons.Count > 0 ? 0 : -1;
            UpdateSelection();
        }

        private void ReasonList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!_sixStepMode)
                UpdateSelection();
        }

        private void DetailsBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (!_sixStepMode)
                UpdateOk();
        }

        private void UpdateSelection()
        {
            SelectedReason = ReasonList.SelectedItem as ManualDowntimeReasonEntry;
            DetailsPanel.Visibility = SelectedReason != null && SelectedReason.NeedsDetails
                ? Visibility.Visible
                : Visibility.Collapsed;
            UpdateOk();
        }

        private void UpdateOk()
        {
            if (_sixStepMode)
            {
                if (_step < 4)
                    OkButton.IsEnabled = StepOptionList.SelectedItem != null;
                else
                    OkButton.IsEnabled = GeneratedError != null;
                return;
            }

            OkButton.IsEnabled = SelectedReason != null
                && (!SelectedReason.NeedsDetails || DetailsBox.Text.Trim().Length > 0);
        }

        private void BackButton_Click(object sender, RoutedEventArgs e)
        {
            if (_sixStepMode && _step > 0)
                ShowStep(_step - 1);
        }

        private void OkButton_Click(object sender, RoutedEventArgs e)
        {
            if (!OkButton.IsEnabled)
                return;

            if (_sixStepMode)
            {
                if (_step < 4)
                {
                    ShowStep(_step + 1);
                    return;
                }

                RefreshSixStepPreview();
                if (GeneratedError == null)
                    return;

                DialogResult = true;
                return;
            }

            GeneratedError = _provider.ToHiveError(SelectedReason, Details);
            if (GeneratedError == null)
                return;

            DialogResult = true;
        }

        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            GeneratedError = null;
            DialogResult = false;
        }
    }
}
