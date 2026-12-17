using Blish_HUD;
using Blish_HUD.Content;
using Blish_HUD.Controls;
using Blish_HUD.Graphics.UI;
using Blish_HUD.Input;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using MonoGame.Extended.TextureAtlases;
using System;
using System.Collections.Generic;
using System.Linq;
using CheckableResources = Blish_HUD.Controls.Resources.Checkable;

namespace entrhopi.CornerIconManager
{
    /// <summary>
    /// View used to list the loaded <see cref="CornerIcon"/>s so that they can be rearranged
    /// and decluttered. Replicates the Corner Icons tab from Blish HUD PR #1077.
    /// </summary>
    internal sealed class CornerIconsView : View
    {
        private const int MENU_ITEM_HEIGHT   = 40;
        private const int ROW_PADDING        = 12;
        private const int RESET_BUTTON_AREA  = 42;
        private const int RESET_BUTTON_WIDTH = 240;

        private readonly CornerIconController _controller = null;
        private readonly List<CornerIconMenuItem> _cornerIconMenuItems = new List<CornerIconMenuItem>();
        private readonly object _refreshLock = new object();

        private Panel _cornerIconsPanel;
        private Label _hintLabel;
        private Menu _cornerIconsList;
        private StandardButton _resetButton;
        private bool _refreshQueued;
        private bool _unloaded;

        public CornerIconsView(CornerIconController controller)
        {
            _controller = controller ?? throw new ArgumentNullException(nameof(controller));
        }

        protected override void Build(Container buildPanel)
        {
            _unloaded = false;

            _cornerIconsPanel = new Panel
            {
                ShowBorder = true,
                Width      = buildPanel.Width,
                Height     = buildPanel.Height - RESET_BUTTON_AREA,
                Title      = CornerIconManagerStrings.TabName,
                CanScroll  = true,
                Parent     = buildPanel
            };

            int contentWidth = _cornerIconsPanel.ContentRegion.Width - (ROW_PADDING * 2);

            _hintLabel = new Label
            {
                Text      = CornerIconManagerStrings.Hint,
                Width     = contentWidth,
                Height    = 28,
                TextColor = Color.LightGray,
                Parent    = _cornerIconsPanel
            };

            _cornerIconsList = new Menu
            {
                MenuItemHeight = MENU_ITEM_HEIGHT,
                Width          = contentWidth,
                Top            = _hintLabel.Bottom,
                Parent         = _cornerIconsPanel
            };

            _resetButton = new StandardButton
            {
                Text             = CornerIconManagerStrings.ResetButton,
                Width            = RESET_BUTTON_WIDTH,
                Height           = 30,
                Left             = (buildPanel.Width - RESET_BUTTON_WIDTH) / 2,
                Top              = _cornerIconsPanel.Bottom + 6,
                BasicTooltipText = CornerIconManagerStrings.ResetButtonTooltip,
                Parent           = buildPanel
            };

            _resetButton.Click += OnResetButtonClick;

            _controller.Changed += OnControllerChanged;

            BuildCornerIconMenuItems();
        }

        private void OnResetButtonClick(object sender, MouseEventArgs e)
        {
            _controller.ResetToDefaults();
        }

        private void OnControllerChanged(object sender, EventArgs e)
        {
            QueueRefresh();
        }

        private void QueueRefresh()
        {
            if (_unloaded) return;

            lock (_refreshLock)
            {
                if (_refreshQueued) return;
                _refreshQueued = true;
            }

            GameService.Overlay.QueueMainThreadUpdate(_ =>
            {
                lock (_refreshLock)
                {
                    _refreshQueued = false;
                }

                if (!_unloaded)
                {
                    RefreshView();
                }
            });
        }

        private void RefreshView()
        {
            if (_cornerIconsPanel == null) return;

            _cornerIconsPanel.Title = CornerIconManagerStrings.TabName;
            _hintLabel.Text = CornerIconManagerStrings.Hint;
            _resetButton.Text = CornerIconManagerStrings.ResetButton;
            _resetButton.BasicTooltipText = CornerIconManagerStrings.ResetButtonTooltip;

            int contentWidth = _cornerIconsPanel.ContentRegion.Width - (ROW_PADDING * 2);
            _hintLabel.Width = contentWidth;
            _cornerIconsList.Width = contentWidth;
            _cornerIconsList.Top = _hintLabel.Bottom;

            RefreshCornerIconMenuItems();
        }

        private void BuildCornerIconMenuItems()
        {
            IReadOnlyList<CornerIcon> allIcons = _controller.GetAllIcons();
            List<CornerIcon> orderedIcons = allIcons.Where(icon => !_controller.IsExempt(icon)).ToList();

            foreach (CornerIcon cornerIcon in allIcons)
            {
                CornerIcon currentCornerIcon = cornerIcon;
                bool isExempt = _controller.IsExempt(cornerIcon);
                string name = _controller.GetName(cornerIcon);
                string displayName = string.IsNullOrWhiteSpace(name) ? CornerIconManagerStrings.Unnamed : name;

                int index = isExempt ? -1 : orderedIcons.IndexOf(cornerIcon);

                var menuItem = new CornerIconMenuItem(displayName,
                                                      cornerIcon,
                                                      isExempt ? null : new Action<int>(offset => _controller.MoveCornerIcon(currentCornerIcon, offset)))
                {
                    CanCheck         = !isExempt,
                    Checked          = _controller.IsDecluttered(cornerIcon),
                    CanMoveUp        = index > 0,
                    CanMoveDown      = index >= 0 && index < orderedIcons.Count - 1,
                    BasicTooltipText = isExempt ? $"{displayName}\n\n{CornerIconManagerStrings.ExemptTooltip}" : displayName,
                    Parent           = _cornerIconsList
                };

                menuItem.CheckedChanged += (sender, e) => _controller.SetDecluttered(currentCornerIcon, e.Checked);

                _cornerIconMenuItems.Add(menuItem);
            }
        }

        private void RefreshCornerIconMenuItems()
        {
            if (_cornerIconsList?.Parent == null) return;

            foreach (CornerIconMenuItem menuItem in _cornerIconMenuItems)
            {
                menuItem.Dispose();
            }

            _cornerIconMenuItems.Clear();

            BuildCornerIconMenuItems();
        }

        protected override void Unload()
        {
            _unloaded = true;

            _controller.Changed -= OnControllerChanged;

            if (_resetButton != null)
            {
                _resetButton.Click -= OnResetButtonClick;
                _resetButton.Dispose();
                _resetButton = null;
            }

            foreach (CornerIconMenuItem menuItem in _cornerIconMenuItems)
            {
                menuItem.Dispose();
            }

            _cornerIconMenuItems.Clear();

            if (_cornerIconsPanel != null)
            {
                _cornerIconsPanel.Dispose();
                _cornerIconsPanel = null;
            }

            _cornerIconsList = null;
            _hintLabel = null;

            base.Unload();
        }

        /// <summary>
        /// A <see cref="MenuItem"/> with a checkbox, the corner icon and move up/down arrow
        /// buttons on its right side. Blish HUD's MenuItem only draws a checkbox or an icon
        /// (not both) and has no padding controls, so the row layout is painted here.
        /// </summary>
        private sealed class CornerIconMenuItem : MenuItem
        {
            private const int ICON_PADDING       = 10;
            private const int ICON_SIZE          = 32;
            private const int CHECKBOX_SPACE     = 42;
            private const int MOVE_BUTTONS_SPACE = 68;
            private const int ARROW_SIZE         = 24;
            private const int ARROW_MARGIN       = 8;
            private const int ARROW_SPACING      = 4;

            private static readonly AsyncTexture2D _textureArrow = AsyncTexture2D.FromAssetId(156057);

            private readonly Action<int> _moveAction;

            public bool CanMoveUp   { get; set; }
            public bool CanMoveDown { get; set; }

            public CornerIconMenuItem(string text, CornerIcon cornerIcon, Action<int> moveAction) : base(text, cornerIcon.Icon)
            {
                _moveAction = moveAction;
            }

            private Rectangle CheckboxBounds => new Rectangle(ICON_PADDING,
                                                              this.MenuItemHeight / 2 - ICON_SIZE / 2,
                                                              ICON_SIZE,
                                                              ICON_SIZE);

            private Rectangle UpButtonBounds
            {
                get
                {
                    int left = this.Width - ARROW_MARGIN - ARROW_SIZE - ARROW_SPACING - ARROW_SIZE;

                    return new Rectangle(left,
                                         this.Height / 2 - ARROW_SIZE / 2,
                                         ARROW_SIZE,
                                         ARROW_SIZE);
                }
            }

            private Rectangle DownButtonBounds => new Rectangle(this.UpButtonBounds.Right + ARROW_SPACING,
                                                                this.Height / 2 - ARROW_SIZE / 2,
                                                                ARROW_SIZE,
                                                                ARROW_SIZE);

            public override void PaintBeforeChildren(SpriteBatch spriteBatch, Rectangle bounds)
            {
                int currentLeftSidePadding = ICON_PADDING;
                int itemTop = this.MenuItemHeight / 2 - ICON_SIZE / 2;

                if (this.CanCheck)
                {
                    string state = this.Checked ? "-checked" : "-unchecked";
                    string extension = this.MouseOver
                                    && this.RelativeMousePosition.Y <= this.MenuItemHeight
                                    && this.CheckboxBounds.Contains(this.RelativeMousePosition)
                                           ? "-active"
                                           : string.Empty;

                    if (!this.Enabled)
                    {
                        extension = "-disabled";
                    }

                    TextureRegion2D checkboxSprite = CheckableResources.TextureRegionsCheckbox.First(cb => cb.Name == $"checkbox/cb{state}{extension}");

                    spriteBatch.DrawOnCtrl(this, checkboxSprite, this.CheckboxBounds);

                    currentLeftSidePadding += ICON_SIZE + ICON_PADDING;
                }
                else
                {
                    // Keep the icon of an exempt row aligned with the icons of the other rows.
                    currentLeftSidePadding += CHECKBOX_SPACE;
                }

                if (this.Icon != null)
                {
                    spriteBatch.DrawOnCtrl(this,
                                           this.Icon,
                                           new Rectangle(currentLeftSidePadding, itemTop, ICON_SIZE, ICON_SIZE));

                    currentLeftSidePadding += ICON_SIZE + ICON_PADDING;
                }

                int rightPadding = _moveAction != null ? MOVE_BUTTONS_SPACE : 0;

                spriteBatch.DrawStringOnCtrl(this,
                                             _text,
                                             Content.DefaultFont16,
                                             new Rectangle(currentLeftSidePadding, 0, this.Width - (currentLeftSidePadding - ICON_PADDING) - rightPadding, this.MenuItemHeight),
                                             _textColor,
                                             true,
                                             true);

                if (_moveAction != null)
                {
                    DrawMoveArrow(spriteBatch, this.UpButtonBounds,   MathHelper.Pi, this.CanMoveUp);
                    DrawMoveArrow(spriteBatch, this.DownButtonBounds, 0f,            this.CanMoveDown);
                }
            }

            private void DrawMoveArrow(SpriteBatch spriteBatch, Rectangle bounds, float rotation, bool enabled)
            {
                // MonoGame treats the destination rectangle's location as the rotation pivot, so
                // pivot the draw around the center of the clickable bounds and rotate around the
                // center of the actual texture.
                var drawBounds = new Rectangle(bounds.Center.X, bounds.Center.Y, bounds.Width, bounds.Height);
                var origin     = new Vector2(_textureArrow.Width / 2f, _textureArrow.Height / 2f);

                spriteBatch.DrawOnCtrl(this,
                                       _textureArrow,
                                       drawBounds,
                                       null,
                                       Color.White * (enabled ? 0.85f : 0.2f),
                                       rotation,
                                       origin);
            }

            protected override void OnClick(MouseEventArgs e)
            {
                if (_moveAction != null)
                {
                    if (this.UpButtonBounds.Contains(this.RelativeMousePosition))
                    {
                        if (this.CanMoveUp)
                        {
                            Content.PlaySoundEffectByName("button-click");
                            _moveAction(-1);
                        }

                        return;
                    }

                    if (this.DownButtonBounds.Contains(this.RelativeMousePosition))
                    {
                        if (this.CanMoveDown)
                        {
                            Content.PlaySoundEffectByName("button-click");
                            _moveAction(1);
                        }

                        return;
                    }
                }

                base.OnClick(e);
            }
        }
    }
}
