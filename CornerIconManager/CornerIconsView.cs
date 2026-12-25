using Blish_HUD;
using Blish_HUD.Content;
using Blish_HUD.Controls;
using Blish_HUD.Graphics.UI;
using Blish_HUD.Input;
using Blish_HUD.Modules;
using Blish_HUD.Settings;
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
    /// and decluttered, and to move the corner icon bar anywhere on the game window.
    /// </summary>
    internal sealed class CornerIconsView : View
    {
        private const int MENU_ITEM_HEIGHT              = 40;
        private const int ROW_PADDING                   = 12;
        private const int KEYBINDING_HEIGHT             = 24;
        private const int COLUMN_GAP                    = 12;
        private const int LEFT_COLUMN_PERCENT           = 52;
        private const int RESET_BUTTON_WIDTH            = 240;
        private const int RESET_POSITION_BUTTON_WIDTH   = 200;
        private const int RESET_BUTTON_HEIGHT           = 30;
        private const int BOTTOM_PADDING                = 6;
        private const int BOTTOM_CONTROL_GAP            = 4;
        private const int BOTTOM_AREA_HEIGHT            = BOTTOM_PADDING + KEYBINDING_HEIGHT + BOTTOM_CONTROL_GAP + RESET_BUTTON_HEIGHT + BOTTOM_PADDING;

        private const int POSITION_ROOT_PADDING         = 10;
        private const int POSITION_ROW_HEIGHT           = 32;
        private const int POSITION_CONTROL_HEIGHT       = 27;
        private const int POSITION_ROW_SPACING          = 8;
        private const int POSITION_LABEL_WIDTH          = 20;
        private const int POSITION_TEXTBOX_WIDTH        = 80;
        private const int POSITION_UNIT_WIDTH           = 22;
        private const int POSITION_SLIDER_MIN_WIDTH     = 80;
        private const int DIRECTION_LABEL_WIDTH         = 90;

        private static readonly CornerIconDirection[] DirectionValues =
        {
            CornerIconDirection.LeftToRight,
            CornerIconDirection.RightToLeft,
            CornerIconDirection.TopToBottom,
            CornerIconDirection.BottomToTop
        };

        private const int MOVE_BUTTON_SIZE              = 32;
        private const int MOVE_BUTTON_GAP               = 4;
        private const int MOVE_ARROW_SIZE               = 20;

        private readonly CornerIconController _controller;
        private readonly CornerIconPositioner _positioner;
        private readonly SettingEntry<KeyBinding> _toggleCornerIconDeclutter;
        private readonly List<CornerIconMenuItem> _cornerIconMenuItems = new List<CornerIconMenuItem>();
        private readonly object _refreshLock = new object();

        private Panel _cornerIconsPanel;
        private KeybindingAssigner _keybindingAssigner;
        private Label _hintLabel;
        private Menu _cornerIconsList;
        private StandardButton _resetButton;

        private Panel _positioningPanel;
        private FlowPanel _positioningRoot;
        private Label _positionInfoLabel;
        private Label _nexusShimHintLabel;
        private Panel _directionRow;
        private Label _directionLabel;
        private Dropdown _directionDropdown;
        private AxisRow _xRow;
        private AxisRow _yRow;
        private Checkbox _nativeLayoutCheckbox;
        private Label _moveStepLabel;
        private StandardButton _resetPositionButton;

        private bool _refreshQueued;
        private bool _positionSyncQueued;
        private bool _syncing;
        private bool _unloaded;

        public CornerIconsView(CornerIconController controller, CornerIconPositioner positioner, SettingEntry<KeyBinding> toggleCornerIconDeclutter)
        {
            _controller = controller ?? throw new ArgumentNullException(nameof(controller));
            _positioner = positioner ?? throw new ArgumentNullException(nameof(positioner));
            _toggleCornerIconDeclutter = toggleCornerIconDeclutter ?? throw new ArgumentNullException(nameof(toggleCornerIconDeclutter));
        }

        protected override void Build(Container buildPanel)
        {
            _unloaded = false;

            int contentHeight = buildPanel.Height - BOTTOM_AREA_HEIGHT;
            int availableWidth = buildPanel.Width;
            int leftWidth = Math.Max(0, (int)Math.Round((availableWidth - COLUMN_GAP) * (LEFT_COLUMN_PERCENT / 100.0)));
            int rightWidth = Math.Max(0, availableWidth - COLUMN_GAP - leftWidth);
            int rightLeft = leftWidth + COLUMN_GAP;

            // Left column: corner icon list and declutter controls.
            _cornerIconsPanel = new Panel
            {
                ShowBorder = true,
                Width      = leftWidth,
                Height     = contentHeight,
                Title      = CornerIconManagerStrings.TabName,
                CanScroll  = true,
                Parent     = buildPanel
            };

            int contentWidth = _cornerIconsPanel.ContentRegion.Width - (ROW_PADDING * 2);

            _hintLabel = new Label
            {
                Width          = contentWidth,
                Text           = CornerIconManagerStrings.Hint,
                WrapText       = true,
                AutoSizeWidth  = false,
                AutoSizeHeight = true,
                TextColor      = Color.LightGray,
                Parent         = _cornerIconsPanel
            };

            _cornerIconsList = new Menu
            {
                MenuItemHeight = MENU_ITEM_HEIGHT,
                Width          = contentWidth,
                Top            = _hintLabel.Bottom,
                Parent         = _cornerIconsPanel
            };

            int keybindingTop = _cornerIconsPanel.Bottom + BOTTOM_PADDING;
            int resetTop = keybindingTop + KEYBINDING_HEIGHT + BOTTOM_CONTROL_GAP;

            _keybindingAssigner = new KeybindingAssigner(_toggleCornerIconDeclutter.Value)
            {
                KeyBindingName   = CornerIconManagerStrings.ToggleDeclutterDisplayName,
                BasicTooltipText = CornerIconManagerStrings.ToggleDeclutterDescription,
                NameWidth        = Math.Min(300, Math.Max(140, contentWidth - 180)),
                Location         = new Point(Math.Max(0, (leftWidth - contentWidth) / 2), keybindingTop),
                Size             = new Point(contentWidth, KEYBINDING_HEIGHT),
                Parent           = buildPanel
            };

            _keybindingAssigner.BindingChanged += OnKeybindingChanged;

            _resetButton = new StandardButton
            {
                Text             = CornerIconManagerStrings.ResetButton,
                Width            = RESET_BUTTON_WIDTH,
                Height           = RESET_BUTTON_HEIGHT,
                Left             = Math.Max(0, (leftWidth - RESET_BUTTON_WIDTH) / 2),
                Top              = resetTop,
                BasicTooltipText = CornerIconManagerStrings.ResetButtonTooltip,
                Parent           = buildPanel
            };

            // Right column: corner icon bar positioning.
            _positioningPanel = new Panel
            {
                ShowBorder = true,
                Width      = rightWidth,
                Height     = contentHeight,
                Left       = rightLeft,
                Top        = 0,
                Title      = CornerIconManagerStrings.PositioningTitle,
                Parent     = buildPanel
            };

            _positioningRoot = new FlowPanel
            {
                Location            = Point.Zero,
                Size                = _positioningPanel.ContentRegion.Size,
                FlowDirection       = ControlFlowDirection.SingleTopToBottom,
                ControlPadding      = new Vector2(0, POSITION_ROW_SPACING),
                OuterControlPadding = new Vector2(POSITION_ROOT_PADDING, POSITION_ROOT_PADDING),
                Parent              = _positioningPanel
            };

            int rowWidth = Math.Max(0, _positioningRoot.Width - (POSITION_ROOT_PADDING * 2));

            _positionInfoLabel = new Label
            {
                Width          = rowWidth,
                Text           = BuildPositionInfoText(),
                WrapText       = true,
                AutoSizeWidth  = false,
                AutoSizeHeight = true,
                TextColor      = Color.LightGray,
                Parent         = _positioningRoot
            };

            if (IsNexusShimEnabled())
            {
                _nexusShimHintLabel = new Label
                {
                    Width          = rowWidth,
                    Text           = CornerIconManagerStrings.NexusShimHint,
                    WrapText       = true,
                    AutoSizeWidth  = false,
                    AutoSizeHeight = true,
                    TextColor      = Control.StandardColors.Yellow,
                    Parent         = _positioningRoot
                };
            }

            CreateDirectionRow(rowWidth);
            _xRow = MakeAxisRow("X", rowWidth, () => _positioner.MinX, () => _positioner.X, () => _positioner.MaxX, _positioner.SetX);
            _yRow = MakeAxisRow("Y", rowWidth, () => _positioner.MinY, () => _positioner.Y, () => _positioner.MaxY, _positioner.SetY);

            if (!_positioner.BlishHasNativeIconLayoutSupport)
            {
                _nativeLayoutCheckbox = new Checkbox
                {
                    Text             = CornerIconManagerStrings.NativeLayoutLabel,
                    Checked          = _positioner.NativeLayoutEnabled,
                    Size             = new Point(rowWidth, POSITION_ROW_HEIGHT),
                    BasicTooltipText = CornerIconManagerStrings.NativeLayoutTooltip,
                    Parent           = _positioningRoot
                };

                _nativeLayoutCheckbox.CheckedChanged += OnNativeLayoutCheckedChanged;
            }

            CreateMovePad(rowWidth);

            _resetPositionButton = new StandardButton
            {
                Text             = CornerIconManagerStrings.ResetPositionButton,
                Width            = RESET_POSITION_BUTTON_WIDTH,
                Height           = RESET_BUTTON_HEIGHT,
                Left             = rightLeft + Math.Max(0, (rightWidth - RESET_POSITION_BUTTON_WIDTH) / 2),
                Top              = resetTop,
                BasicTooltipText = CornerIconManagerStrings.ResetPositionButtonTooltip,
                Parent           = buildPanel
            };

            _resetButton.Click += OnResetButtonClick;
            _resetPositionButton.Click += OnResetPositionButtonClick;
            _controller.Changed += OnControllerChanged;
            _positioner.LayoutChanged += OnPositionerLayoutChanged;

            BuildCornerIconMenuItems();
            SyncPositioning();
        }

        private void OnResetButtonClick(object sender, MouseEventArgs e)
        {
            _controller.ResetToDefaults();
        }

        private void OnResetPositionButtonClick(object sender, MouseEventArgs e)
        {
            _positioner.ResetToBlishDefaults();
            SyncPositioning();
        }

        private void OnKeybindingChanged(object sender, EventArgs e)
        {
            GameService.Settings.Save();
        }

        private void OnControllerChanged(object sender, EventArgs e)
        {
            QueueRefresh();
        }

        private void OnPositionerLayoutChanged(object sender, EventArgs e)
        {
            QueuePositionSync();
        }

        private void OnNativeLayoutCheckedChanged(object sender, CheckChangedEvent e)
        {
            if (_syncing) return;

            _positioner.SetNativeLayout(e.Checked);
            SyncPositioning();
        }

        private void OnDirectionDropdownValueChanged(object sender, Blish_HUD.Controls.ValueChangedEventArgs e)
        {
            if (_syncing || _directionDropdown == null) return;

            int index = _directionDropdown.Items.IndexOf(e.CurrentValue);

            if (index >= 0 && index < DirectionValues.Length)
            {
                _positioner.SetDirection(DirectionValues[index]);
            }

            SyncPositioning();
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

        private void QueuePositionSync()
        {
            if (_unloaded) return;

            lock (_refreshLock)
            {
                if (_positionSyncQueued) return;
                _positionSyncQueued = true;
            }

            GameService.Overlay.QueueMainThreadUpdate(_ =>
            {
                lock (_refreshLock)
                {
                    _positionSyncQueued = false;
                }

                if (!_unloaded)
                {
                    SyncPositioning();
                }
            });
        }

        private void RefreshView()
        {
            if (_cornerIconsPanel == null) return;

            _cornerIconsPanel.Title = CornerIconManagerStrings.TabName;
            _resetButton.Text = CornerIconManagerStrings.ResetButton;
            _resetButton.BasicTooltipText = CornerIconManagerStrings.ResetButtonTooltip;

            int contentWidth = _cornerIconsPanel.ContentRegion.Width - (ROW_PADDING * 2);
            _keybindingAssigner.KeyBindingName = CornerIconManagerStrings.ToggleDeclutterDisplayName;
            _keybindingAssigner.BasicTooltipText = CornerIconManagerStrings.ToggleDeclutterDescription;
            _keybindingAssigner.Width = contentWidth;
            _keybindingAssigner.Left = Math.Max(0, (_cornerIconsPanel.Width - contentWidth) / 2);
            _hintLabel.Width = contentWidth;
            _hintLabel.Text = CornerIconManagerStrings.Hint;
            _cornerIconsList.Width = contentWidth;
            _cornerIconsList.Top = _hintLabel.Bottom;

            RefreshCornerIconMenuItems();

            if (_positioningPanel != null)
            {
                _positioningPanel.Title = CornerIconManagerStrings.PositioningTitle;
                _resetPositionButton.Text = CornerIconManagerStrings.ResetPositionButton;
                _resetPositionButton.BasicTooltipText = CornerIconManagerStrings.ResetPositionButtonTooltip;

                if (_nexusShimHintLabel != null)
                {
                    _nexusShimHintLabel.Text = CornerIconManagerStrings.NexusShimHint;
                }

                if (_nativeLayoutCheckbox != null)
                {
                    _nativeLayoutCheckbox.Text = CornerIconManagerStrings.NativeLayoutLabel;
                    _nativeLayoutCheckbox.BasicTooltipText = CornerIconManagerStrings.NativeLayoutTooltip;
                }

                if (_directionLabel != null)
                {
                    _directionLabel.Text = CornerIconManagerStrings.DirectionLabel;
                    _directionLabel.BasicTooltipText = CornerIconManagerStrings.DirectionTooltip;
                }

                if (_directionDropdown != null)
                {
                    _directionDropdown.BasicTooltipText = CornerIconManagerStrings.DirectionTooltip;
                }

                SyncPositioning();
            }
        }

        private static bool IsNexusShimEnabled()
        {
            IReadOnlyList<ModuleManager> modules = GameService.Module?.Modules;

            if (modules == null) return false;

            foreach (ModuleManager module in modules)
            {
                if (module == null || !module.Enabled || module.Manifest == null) continue;

                if (string.Equals(module.Manifest.Namespace, "fs.nexusshim", StringComparison.OrdinalIgnoreCase)
                 || string.Equals(module.Manifest.Name, "Nexus Shim", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        private void CreateDirectionRow(int rowWidth)
        {
            _directionRow = new Panel
            {
                Size   = new Point(rowWidth, POSITION_ROW_HEIGHT),
                Parent = _positioningRoot
            };

            int controlTop = (POSITION_ROW_HEIGHT - POSITION_CONTROL_HEIGHT) / 2;

            _directionLabel = new Label
            {
                Text              = CornerIconManagerStrings.DirectionLabel,
                Location          = new Point(0, controlTop),
                Size              = new Point(DIRECTION_LABEL_WIDTH, POSITION_CONTROL_HEIGHT),
                VerticalAlignment = VerticalAlignment.Middle,
                BasicTooltipText  = CornerIconManagerStrings.DirectionTooltip,
                Parent            = _directionRow
            };

            int dropdownLeft = DIRECTION_LABEL_WIDTH + POSITION_ROW_SPACING;

            _directionDropdown = new Dropdown
            {
                Location         = new Point(dropdownLeft, controlTop),
                Size             = new Point(Math.Max(POSITION_SLIDER_MIN_WIDTH, rowWidth - dropdownLeft), POSITION_CONTROL_HEIGHT),
                BasicTooltipText = CornerIconManagerStrings.DirectionTooltip,
                Parent           = _directionRow
            };

            PopulateDirectionItems();
            _directionDropdown.ValueChanged += OnDirectionDropdownValueChanged;
        }

        private void PopulateDirectionItems()
        {
            if (_directionDropdown == null) return;

            string[] labels = GetDirectionLabels();

            if (_directionDropdown.Items.Count != labels.Length)
            {
                _directionDropdown.Items.Clear();

                foreach (string label in labels)
                {
                    _directionDropdown.Items.Add(label);
                }

                return;
            }

            for (int i = 0; i < labels.Length; i++)
            {
                if (!string.Equals(_directionDropdown.Items[i], labels[i], StringComparison.Ordinal))
                {
                    _directionDropdown.Items[i] = labels[i];
                }
            }
        }

        private static string[] GetDirectionLabels()
        {
            return new[]
            {
                CornerIconManagerStrings.DirectionLeftToRight,
                CornerIconManagerStrings.DirectionRightToLeft,
                CornerIconManagerStrings.DirectionTopToBottom,
                CornerIconManagerStrings.DirectionBottomToTop
            };
        }

        private static string GetDirectionLabel(CornerIconDirection direction)
        {
            switch (direction)
            {
                case CornerIconDirection.RightToLeft: return CornerIconManagerStrings.DirectionRightToLeft;
                case CornerIconDirection.TopToBottom: return CornerIconManagerStrings.DirectionTopToBottom;
                case CornerIconDirection.BottomToTop: return CornerIconManagerStrings.DirectionBottomToTop;
                default: return CornerIconManagerStrings.DirectionLeftToRight;
            }
        }

        private AxisRow MakeAxisRow(string title, int rowWidth, Func<int> min, Func<int> get, Func<int> max, Action<int> set)
        {
            var row = new Panel
            {
                Size   = new Point(rowWidth, POSITION_ROW_HEIGHT),
                Parent = _positioningRoot
            };

            int controlTop = (POSITION_ROW_HEIGHT - POSITION_CONTROL_HEIGHT) / 2;

            new Label
            {
                Text              = title,
                Location          = new Point(0, controlTop),
                Size              = new Point(POSITION_LABEL_WIDTH, POSITION_CONTROL_HEIGHT),
                VerticalAlignment = VerticalAlignment.Middle,
                Parent            = row
            };

            int fixedWidth = POSITION_LABEL_WIDTH + POSITION_TEXTBOX_WIDTH + POSITION_UNIT_WIDTH + (POSITION_ROW_SPACING * 3);
            int sliderWidth = Math.Max(POSITION_SLIDER_MIN_WIDTH, rowWidth - fixedWidth);
            int sliderLeft = POSITION_LABEL_WIDTH + POSITION_ROW_SPACING;
            int boxLeft = sliderLeft + sliderWidth + POSITION_ROW_SPACING;
            int unitLeft = boxLeft + POSITION_TEXTBOX_WIDTH + POSITION_ROW_SPACING;

            var data = new AxisRow
            {
                Row = row,
                Min = min,
                Get = get,
                Max = max,
                Set = set
            };

            data.Bar = new TrackBar
            {
                MinValue = 0,
                MaxValue = 1,
                Location = new Point(sliderLeft, (POSITION_ROW_HEIGHT - 16) / 2),
                Size     = new Point(sliderWidth, 16),
                Parent   = row
            };

            data.Box = new TextBox
            {
                Location = new Point(boxLeft, controlTop),
                Size     = new Point(POSITION_TEXTBOX_WIDTH, POSITION_CONTROL_HEIGHT),
                Parent   = row
            };

            new Label
            {
                Text              = "px",
                Location          = new Point(unitLeft, controlTop),
                Size              = new Point(POSITION_UNIT_WIDTH, POSITION_CONTROL_HEIGHT),
                VerticalAlignment = VerticalAlignment.Middle,
                Parent            = row
            };

            data.Bar.ValueChanged += (sender, e) => {
                if (_syncing) return;
                set((int)e.Value);
                SyncPositioning();
            };

            EventHandler<EventArgs> commit = (sender, e) => CommitText(data);
            data.Box.EnterPressed += commit;
            data.Box.InputFocusChanged += (sender, e) => {
                if (!e.Value) CommitText(data);
            };

            return data;
        }

        private void CreateMovePad(int rowWidth)
        {
            int padSize = (MOVE_BUTTON_SIZE * 3) + (MOVE_BUTTON_GAP * 2);
            int padLeft = Math.Max(0, (rowWidth - padSize) / 2);
            int secondColumn = MOVE_BUTTON_SIZE + MOVE_BUTTON_GAP;
            int thirdColumn = secondColumn * 2;

            var pad = new Panel
            {
                Size   = new Point(rowWidth, padSize),
                Parent = _positioningRoot
            };

            AddDirectionButton(pad, new Point(padLeft + secondColumn,             0),                MathHelper.Pi,            CornerIconManagerStrings.MoveUpTooltip,    0, -1);
            AddDirectionButton(pad, new Point(padLeft,                secondColumn),                MathHelper.PiOver2,       CornerIconManagerStrings.MoveLeftTooltip, -1,  0);
            AddDirectionButton(pad, new Point(padLeft + thirdColumn,  secondColumn),               -MathHelper.PiOver2,       CornerIconManagerStrings.MoveRightTooltip,  1,  0);
            AddDirectionButton(pad, new Point(padLeft + secondColumn, thirdColumn),                0f,                       CornerIconManagerStrings.MoveDownTooltip,   0,  1);

            _moveStepLabel = new Label
            {
                Text                = _positioner.GridStepPx + "px",
                Location            = new Point(padLeft + secondColumn, secondColumn),
                Size                = new Point(MOVE_BUTTON_SIZE, MOVE_BUTTON_SIZE),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment   = VerticalAlignment.Middle,
                TextColor           = Color.LightGray,
                Parent              = pad
            };
        }

        private void AddDirectionButton(Panel pad, Point location, float rotation, string tooltip, int stepX, int stepY)
        {
            var button = new DirectionButton(rotation)
            {
                Location         = location,
                BasicTooltipText = tooltip,
                Parent           = pad
            };

            button.Click += (sender, e) => MoveByGrid(stepX, stepY);
        }

        private void MoveByGrid(int stepX, int stepY)
        {
            _positioner.MoveByGrid(stepX, stepY);
            SyncPositioning();
        }

        private void CommitText(AxisRow row)
        {
            if (_syncing) return;

            if (int.TryParse((row.Box.Text ?? string.Empty).Trim(), out int value))
            {
                row.Set(value);
            }

            // Also snaps invalid / out-of-range text back to a valid number.
            SyncPositioning();
        }

        private void SyncPositioning()
        {
            if (_positioningRoot == null || _xRow == null || _yRow == null) return;

            _syncing = true;

            try
            {
                PopulateDirectionItems();

                if (_directionDropdown != null)
                {
                    string directionLabel = GetDirectionLabel(_positioner.Direction);

                    if (!string.Equals(_directionDropdown.SelectedItem, directionLabel, StringComparison.Ordinal))
                    {
                        _directionDropdown.SelectedItem = directionLabel;
                    }
                }

                SyncAxis(_xRow);
                SyncAxis(_yRow);

                if (_nativeLayoutCheckbox != null && _nativeLayoutCheckbox.Checked != _positioner.NativeLayoutEnabled)
                {
                    _nativeLayoutCheckbox.Checked = _positioner.NativeLayoutEnabled;
                }

                string stepText = _positioner.GridStepPx + "px";

                if (_moveStepLabel != null && _moveStepLabel.Text != stepText)
                {
                    _moveStepLabel.Text = stepText;
                }

                string infoText = BuildPositionInfoText();

                if (_positionInfoLabel.Text != infoText)
                {
                    _positionInfoLabel.Text = infoText;
                }
            }
            finally
            {
                _syncing = false;
            }
        }

        private static void SyncAxis(AxisRow row)
        {
            int min   = row.Min();
            int max   = row.Max();
            int value = row.Get();
            int barMax = Math.Max(min + 1, max);

            // Keep MinValue and MaxValue valid while changing between ranges
            // whose backward ranges can start beyond the previous maximum.
            if (barMax > row.Bar.MaxValue)
            {
                row.Bar.MaxValue = barMax;
            }

            row.Bar.MinValue = min;
            row.Bar.MaxValue = barMax;
            row.Bar.Value    = value;
            row.Box.Text     = value.ToString();
        }

        private string BuildPositionInfoText()
        {
            Point resolution = _positioner.Resolution;
            float scale = _positioner.Scale;

            return string.Format(CornerIconManagerStrings.PositionInfoResolution, resolution.X, resolution.Y, scale.ToString("0.##"))
                 + "\n"
                 + string.Format(CornerIconManagerStrings.PositionInfoIcons, _positioner.ActiveIconCount, _positioner.BarWidthPx, _positioner.BarHeightPx)
                 + "\n"
                 + string.Format(CornerIconManagerStrings.PositionInfoRange, _positioner.MinX, _positioner.MaxX, _positioner.MinY, _positioner.MaxY);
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
                    Checked          = !_controller.IsDecluttered(cornerIcon),
                    CanMoveUp        = index > 0,
                    CanMoveDown      = index >= 0 && index < orderedIcons.Count - 1,
                    BasicTooltipText = isExempt
                                           ? $"{displayName}\n\n{CornerIconManagerStrings.ExemptTooltip}"
                                           : displayName,
                    Parent           = _cornerIconsList
                };

                menuItem.CheckedChanged += (sender, e) => _controller.SetDecluttered(currentCornerIcon, !e.Checked);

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
            _positioner.LayoutChanged -= OnPositionerLayoutChanged;

            if (_nativeLayoutCheckbox != null)
            {
                _nativeLayoutCheckbox.CheckedChanged -= OnNativeLayoutCheckedChanged;
                _nativeLayoutCheckbox = null;
            }

            if (_directionDropdown != null)
            {
                _directionDropdown.ValueChanged -= OnDirectionDropdownValueChanged;
                _directionDropdown = null;
            }

            _directionRow = null;
            _directionLabel = null;

            if (_resetButton != null)
            {
                _resetButton.Click -= OnResetButtonClick;
                _resetButton.Dispose();
                _resetButton = null;
            }

            if (_resetPositionButton != null)
            {
                _resetPositionButton.Click -= OnResetPositionButtonClick;
                _resetPositionButton.Dispose();
                _resetPositionButton = null;
            }

            if (_keybindingAssigner != null)
            {
                _keybindingAssigner.BindingChanged -= OnKeybindingChanged;
                _keybindingAssigner.Dispose();
                _keybindingAssigner = null;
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

            if (_positioningPanel != null)
            {
                _positioningPanel.Dispose();
                _positioningPanel = null;
            }

            _cornerIconsList = null;
            _hintLabel = null;
            _positioningRoot = null;
            _positionInfoLabel = null;
            _nexusShimHintLabel = null;
            _xRow = null;
            _yRow = null;
            _moveStepLabel = null;

            base.Unload();
        }

        private sealed class AxisRow
        {
            public Panel Row;
            public TrackBar Bar;
            public TextBox Box;
            public Func<int> Min;
            public Func<int> Get;
            public Func<int> Max;
            public Action<int> Set;
        }

        /// <summary>
        /// Square control pad button that draws the corner icon move arrow rotated in the
        /// button's direction.
        /// </summary>
        private sealed class DirectionButton : Control
        {
            private static readonly AsyncTexture2D _textureArrow = AsyncTexture2D.FromAssetId(156057);

            private readonly float _rotation;

            public DirectionButton(float rotation)
            {
                _rotation = rotation;
                this.Size = new Point(MOVE_BUTTON_SIZE, MOVE_BUTTON_SIZE);
            }

            protected override void Paint(SpriteBatch spriteBatch, Rectangle bounds)
            {
                Color background = this.MouseOver ? new Color(78, 78, 78, 235) : new Color(45, 45, 45, 225);
                Color border     = this.MouseOver ? new Color(190, 190, 190, 220) : new Color(125, 125, 125, 180);

                spriteBatch.DrawOnCtrl(this, ContentService.Textures.Pixel, bounds, background);

                spriteBatch.DrawOnCtrl(this, ContentService.Textures.Pixel, new Rectangle(bounds.X,               bounds.Y,               bounds.Width, 1),             border);
                spriteBatch.DrawOnCtrl(this, ContentService.Textures.Pixel, new Rectangle(bounds.X,               bounds.Bottom - 1,      bounds.Width, 1),             border);
                spriteBatch.DrawOnCtrl(this, ContentService.Textures.Pixel, new Rectangle(bounds.X,               bounds.Y,               1,            bounds.Height), border);
                spriteBatch.DrawOnCtrl(this, ContentService.Textures.Pixel, new Rectangle(bounds.Right - 1,       bounds.Y,               1,            bounds.Height), border);

                var arrowBounds = new Rectangle(bounds.Center.X, bounds.Center.Y, MOVE_ARROW_SIZE, MOVE_ARROW_SIZE);
                var origin      = new Vector2(_textureArrow.Width / 2f, _textureArrow.Height / 2f);

                spriteBatch.DrawOnCtrl(this,
                                       _textureArrow,
                                       arrowBounds,
                                       null,
                                       Color.White * (this.MouseOver ? 1f : 0.85f),
                                       _rotation,
                                       origin);
            }

            protected override void OnClick(MouseEventArgs e)
            {
                Content.PlaySoundEffectByName("button-click");
                base.OnClick(e);
            }
        }

        /// <summary>
        /// A <see cref="MenuItem"/> with a checkbox, the corner icon, the icon name and move
        /// up/down arrow buttons on its right side. Blish HUD's MenuItem only draws a checkbox
        /// or an icon (not both) and has no padding controls, so the row layout is painted here.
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
