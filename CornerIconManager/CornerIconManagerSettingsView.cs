using Blish_HUD.Controls;
using Blish_HUD.Input;
using Blish_HUD.Settings.UI.Views;
using System.Linq;

namespace entrhopi.CornerIconManager
{
    /// <summary>
    /// Module settings view shown in Blish HUD's module settings panel. Renders the module
    /// settings through <see cref="SettingsView"/> and adds a shortcut to the Corner Icons tab.
    /// </summary>
    internal sealed class CornerIconManagerSettingsView : SettingsView
    {
        private const int OPEN_BUTTON_WIDTH = 260;

        private readonly Module _module;
        private FlowPanel _settingsPanel;
        private StandardButton _openCornerIconsTabButton;

        public CornerIconManagerSettingsView(Module module) : base(module.SettingsManager.ModuleSettings)
        {
            _module = module;
        }

        protected override void BuildSetting(Container buildPanel)
        {
            base.BuildSetting(buildPanel);

            _settingsPanel = buildPanel.Children.OfType<FlowPanel>().FirstOrDefault();

            if (_settingsPanel == null) return;

            _openCornerIconsTabButton = new StandardButton
            {
                Text             = CornerIconManagerStrings.OpenCornerIconsTabButton,
                Width            = OPEN_BUTTON_WIDTH,
                BasicTooltipText = CornerIconManagerStrings.OpenCornerIconsTabButtonTooltip,
                Parent           = _settingsPanel
            };

            _openCornerIconsTabButton.Click += OnOpenCornerIconsTabButtonClick;
        }

        private void OnOpenCornerIconsTabButtonClick(object sender, MouseEventArgs e)
        {
            _module.OpenCornerIconsTab();
        }

        protected override void Unload()
        {
            if (_openCornerIconsTabButton != null)
            {
                _openCornerIconsTabButton.Click -= OnOpenCornerIconsTabButtonClick;
                _openCornerIconsTabButton = null;
            }

            _settingsPanel?.Dispose();
            _settingsPanel = null;

            base.Unload();
        }
    }
}
