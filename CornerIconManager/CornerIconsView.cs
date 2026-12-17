using Blish_HUD;
using Blish_HUD.Controls;
using Blish_HUD.Graphics.UI;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;

namespace entrhopi.CornerIconManager
{
    /// <summary>
    /// View used to list the loaded <see cref="CornerIcon"/>s so that they can be rearranged
    /// and decluttered.
    /// </summary>
    internal sealed class CornerIconsView : View
    {
        private const int MENU_ITEM_HEIGHT = 40;
        private const int ROW_PADDING      = 12;

        private readonly CornerIconController _controller;
        private readonly List<MenuItem> _cornerIconMenuItems = new List<MenuItem>();
        private readonly object _refreshLock = new object();

        private Panel _cornerIconsPanel;
        private Label _hintLabel;
        private Menu _cornerIconsList;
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
                Height     = buildPanel.Height,
                Title      = "Corner Icons",
                CanScroll  = true,
                Parent     = buildPanel
            };

            int contentWidth = _cornerIconsPanel.ContentRegion.Width - (ROW_PADDING * 2);

            _hintLabel = new Label
            {
                Text      = "Check an icon to declutter it. Use the arrows to move it.",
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

            _controller.Changed += OnControllerChanged;

            BuildCornerIconMenuItems();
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

            int contentWidth = _cornerIconsPanel.ContentRegion.Width - (ROW_PADDING * 2);
            _hintLabel.Width = contentWidth;
            _cornerIconsList.Width = contentWidth;
            _cornerIconsList.Top = _hintLabel.Bottom;

            RefreshCornerIconMenuItems();
        }

        private void BuildCornerIconMenuItems()
        {
            foreach (CornerIcon cornerIcon in _controller.GetAllIcons())
            {
                CornerIcon currentCornerIcon = cornerIcon;
                bool isExempt = _controller.IsExempt(cornerIcon);
                string name = _controller.GetName(cornerIcon);
                string displayName = string.IsNullOrWhiteSpace(name) ? "(Unnamed)" : name;

                var menuItem = new MenuItem(displayName, cornerIcon.Icon)
                {
                    CanCheck         = !isExempt,
                    Checked          = _controller.IsDecluttered(cornerIcon),
                    BasicTooltipText = isExempt
                                           ? $"{displayName}\n\nThis icon is exempt and can not be moved or decluttered."
                                           : displayName,
                    Parent           = _cornerIconsList
                };

                menuItem.CheckedChanged += (sender, e) => _controller.SetDecluttered(currentCornerIcon, e.Checked);

                _cornerIconMenuItems.Add(menuItem);
            }
        }

        private void RefreshCornerIconMenuItems()
        {
            if (_cornerIconsList?.Parent == null) return;

            foreach (MenuItem menuItem in _cornerIconMenuItems)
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

            foreach (MenuItem menuItem in _cornerIconMenuItems)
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
    }
}
