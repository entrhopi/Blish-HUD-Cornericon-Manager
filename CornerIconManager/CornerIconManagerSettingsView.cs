using Blish_HUD;
using Blish_HUD.Controls;
using Blish_HUD.Graphics.UI;
using Blish_HUD.Input;
using Microsoft.Xna.Framework;
using System;

namespace entrhopi.CornerIconManager
{
    /// <summary>
    /// Module settings view shown in Blish HUD's module settings panel with a shortcut to the
    /// Corner Icons tab (which holds the icon list, positioning controls and declutter keybind).
    /// </summary>
    internal sealed class CornerIconManagerSettingsView : View
    {
        private const int OPEN_BUTTON_WIDTH = 260;
        private const int CONTENT_PADDING   = 10;

        private readonly Module _module;
        private FlowPanel _root;
        private StandardButton _openCornerIconsTabButton;

        public CornerIconManagerSettingsView(Module module)
        {
            _module = module;
        }

        protected override void Build(Container buildPanel)
        {
            _root = new FlowPanel
            {
                Location            = Point.Zero,
                Size                = buildPanel.Size,
                FlowDirection       = ControlFlowDirection.SingleTopToBottom,
                ControlPadding      = new Vector2(0, 10),
                OuterControlPadding = new Vector2(CONTENT_PADDING, 15),
                WidthSizingMode     = SizingMode.Fill,
                HeightSizingMode    = SizingMode.AutoSize,
                Parent              = buildPanel
            };

            new Label
            {
                Text           = CornerIconManagerStrings.SettingsHint,
                Width          = Math.Max(1, buildPanel.Width - (CONTENT_PADDING * 2) - 2),
                TextColor      = Color.LightGray,
                WrapText       = true,
                AutoSizeWidth  = false,
                AutoSizeHeight = true,
                Parent         = _root
            };

            _openCornerIconsTabButton = new StandardButton
            {
                Text             = CornerIconManagerStrings.OpenCornerIconsTabButton,
                Width            = OPEN_BUTTON_WIDTH,
                BasicTooltipText = CornerIconManagerStrings.OpenCornerIconsTabButtonTooltip,
                Parent           = _root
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

            _root?.Dispose();
            _root = null;

            base.Unload();
        }
    }
}
