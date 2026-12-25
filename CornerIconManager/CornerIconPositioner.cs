using Blish_HUD;
using Blish_HUD.Controls;
using Blish_HUD.Settings;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Reflection;

namespace entrhopi.CornerIconManager
{
    /// <summary>
    /// Moves the visible corner icon bar anywhere on the game window. The positioning logic is
    /// adapted from Arki83's CustomIconLocations module (MIT licensed).
    /// </summary>
    internal sealed class CornerIconPositioner
    {
        private const int FALLBACK_ICON_SIZE     = 30;
        private const int FALLBACK_ICON_POSITION = 10;

        // Blish's UI scale for the game's "Normal" UI size (GraphicsService.GetScaleRatio(UiSize.Normal)).
        // Grid tiles are normalized to this so one tile is ICON_SIZE pixels at Normal and still scales
        // with the UI size.
        private const float NORMAL_UI_SCALE = 0.897f;

        // Blish's own layout uses these private CornerIcon constants: each icon occupies
        // ICON_SIZE UI units and the bar starts at ICON_SIZE * ICON_POSITION UI units.
        private static readonly int ICON_SIZE           = ResolveCornerIconConstant("ICON_SIZE", FALLBACK_ICON_SIZE);
        private static readonly int ICON_POSITION       = ResolveCornerIconConstant("ICON_POSITION", FALLBACK_ICON_POSITION);
        private static readonly int BLISH_DEFAULT_BAR_X = ICON_SIZE * ICON_POSITION;

        private static int ResolveCornerIconConstant(string fieldName, int fallback)
        {
            try
            {
                FieldInfo field = typeof(CornerIcon).GetField(fieldName, BindingFlags.Static | BindingFlags.NonPublic);

                if (field?.GetValue(null) is int value && value > 0)
                {
                    return value;
                }
            }
            catch
            {
                // Use the fallback when the core constants cannot be read.
            }

            return fallback;
        }

        /// <summary>
        /// Setting value that makes an axis follow Blish HUD's own placement instead of a
        /// fixed position, so the bar stays where Blish HUD puts it until it is moved.
        /// </summary>
        internal const int FOLLOW_BLISH_DEFAULT = -1;

        // Native GW2 menu bar slot pitch is 30 px at Normal UI size (scaled with the UI).
        // 27 px at Normal UI size rounds to 30 Blish UI px rendered art; with a 3 px gap
        // this keeps the native 30 px slot pitch.
        private const int ICON_ART_SIZE_PX = 27;
        private const int ICON_SPACING_PX  = 3;

        private static readonly FieldInfo StandardIconBoundsField =
            typeof(CornerIcon).GetField("_standardIconBounds", BindingFlags.Static | BindingFlags.NonPublic);

        private static readonly FieldInfo ControlSizeField =
            typeof(Control).GetField("_size", BindingFlags.Instance | BindingFlags.NonPublic);

        private static readonly bool BlishHasNativeIconLayout =
            typeof(CornerIcon).GetField("ICON_ART_SIZE", BindingFlags.Static | BindingFlags.NonPublic) != null
         || typeof(CornerIcon).GetField("ICON_SLOT_PITCH", BindingFlags.Static | BindingFlags.NonPublic) != null;

        private static readonly Rectangle OriginalStandardIconBounds =
            StandardIconBoundsField?.GetValue(null) is Rectangle bounds
                ? bounds
                : new Rectangle(0, 0, ICON_SIZE, ICON_SIZE);

        /// <summary>
        /// Distance in game-window pixels the corner icon bar moves per step from the
        /// directional control pad at the current UI size (30 px at Normal UI size).
        /// </summary>
        public int GridStepPx => (int)Math.Round(ICON_SIZE * GetGridScale(Scale));

        private readonly CornerIconController _controller;
        private readonly SettingEntry<int>    _x; // pixels from the left edge of the game window
        private readonly SettingEntry<int>    _y; // pixels from the top edge of the game window
        private readonly SettingEntry<bool>   _nativeLayout;
        private readonly SettingEntry<CornerIconDirection> _direction;

        private readonly object                        _sync = new object();
        private readonly Dictionary<CornerIcon, Point> _desiredLocations = new Dictionary<CornerIcon, Point>();
        private readonly HashSet<CornerIcon>           _trackedLocationIcons = new HashSet<CornerIcon>();
        private readonly HashSet<CornerIcon>           _resizedIcons = new HashSet<CornerIcon>();

        private IReadOnlyList<CornerIcon> _icons = Array.Empty<CornerIcon>();
        private Rectangle               _appliedIconBounds = OriginalStandardIconBounds;
        private bool                     _started;
        private Point                    _lastResolution;
        private float                    _lastScale;
        private int                      _lastBarWidth;
        private int                      _lastBarHeight;
        private int                      _lastX;
        private int                      _lastY;
        private int                      _barWidthPx;
        private int                      _barHeightPx;
        private int                      _minX;
        private int                      _minY;
        private int                      _maxX;
        private int                      _maxY;

        public event EventHandler LayoutChanged;

        public CornerIconPositioner(
            CornerIconController controller,
            SettingEntry<int> x,
            SettingEntry<int> y,
            SettingEntry<bool> nativeLayout,
            SettingEntry<CornerIconDirection> direction)
        {
            _controller = controller ?? throw new ArgumentNullException(nameof(controller));
            _x = x ?? throw new ArgumentNullException(nameof(x));
            _y = y ?? throw new ArgumentNullException(nameof(y));
            _nativeLayout = nativeLayout ?? throw new ArgumentNullException(nameof(nativeLayout));
            _direction = direction ?? throw new ArgumentNullException(nameof(direction));
        }

        // ---------------------------------------------------------------- measurements

        public Point Resolution => GameService.Graphics.Resolution;
        public float Scale => GameService.Graphics.UIScaleMultiplier;
        public int ActiveIconCount => _icons.Count;
        public int BarWidthPx  => _barWidthPx;
        public int BarHeightPx => _barHeightPx;
        public int MinX => _minX;
        public int MinY => _minY;
        public int MaxX => _maxX;
        public int MaxY => _maxY;
        public int X => MathHelper.Clamp(GetRequestedX(Scale), _minX, _maxX);
        public int Y => MathHelper.Clamp(GetRequestedY(), _minY, _maxY);
        public bool NativeLayoutEnabled => _nativeLayout.Value;
        public bool BlishHasNativeIconLayoutSupport => BlishHasNativeIconLayout;
        public void SetNativeLayout(bool enabled) => _nativeLayout.Value = enabled;
        public CornerIconDirection Direction => _direction.Value;
        public void SetDirection(CornerIconDirection direction) => _direction.Value = direction;

        private bool UseNativeLayout => NativeLayoutEnabled || BlishHasNativeIconLayout;
        private bool IsHorizontal => Direction == CornerIconDirection.LeftToRight || Direction == CornerIconDirection.RightToLeft;
        private bool IsReversed => Direction == CornerIconDirection.RightToLeft || Direction == CornerIconDirection.BottomToTop;

        // ---------------------------------------------------------------- lifecycle

        public void Start()
        {
            if (_started) return;
            _started = true;

            Point resolution = Resolution;
            _minX = 0;
            _minY = 0;
            _maxX = resolution.X;
            _maxY = resolution.Y;

            _x.SettingChanged += OnPositionSettingChanged;
            _y.SettingChanged += OnPositionSettingChanged;
            _nativeLayout.SettingChanged += OnNativeLayoutSettingChanged;
            _direction.SettingChanged += OnDirectionSettingChanged;
        }

        public void Shutdown()
        {
            if (!_started) return;
            _started = false;

            _x.SettingChanged -= OnPositionSettingChanged;
            _y.SettingChanged -= OnPositionSettingChanged;
            _nativeLayout.SettingChanged -= OnNativeLayoutSettingChanged;
            _direction.SettingChanged -= OnDirectionSettingChanged;

            lock (_sync)
            {
                foreach (CornerIcon icon in _trackedLocationIcons)
                {
                    icon.PropertyChanged -= OnIconPropertyChanged;
                }

                _trackedLocationIcons.Clear();
                _desiredLocations.Clear();
                _icons = Array.Empty<CornerIcon>();
            }

            RestoreIconVisualDefaults();

            // Blish only re-runs its own icon layout when something changes, so nudge it
            // to put every icon back where it belongs.
            CornerIcon.LeftOffset += 1;
            CornerIcon.LeftOffset -= 1;

            this.LayoutChanged = null;
        }

        public void Update()
        {
            if (!_started) return;

            IReadOnlyList<CornerIcon> displayed = _controller.GetDisplayedIcons();

            if (!SameIcons(displayed, _icons))
            {
                _icons = displayed;
                SyncLocationTracking();
            }

            // Measure once per update so the slider sync and layout share the results.
            // The Blish HUD icon is always the anchor; the other icons extend in the
            // selected direction from it, so its allowed position shifts by the extent
            // of the icons extending toward the left/top when reversed.
            Point resolution = Resolution;
            float scale = Scale;
            int iconCount = _icons.Count;
            bool horizontal = IsHorizontal;
            bool reversed = IsReversed;
            int barWidth;
            int barHeight;
            int anchorOffsetX;
            int anchorOffsetY;

            if (UseNativeLayout)
            {
                float gridScale = GetGridScale(scale);
                bool hasLoadingIcon = iconCount > 0 && _icons.Any(IsLoadingIcon);
                double minStartNorm = 0;
                double maxEndNorm = 0;

                if (iconCount > 0)
                {
                    if (reversed)
                    {
                        double cursor = 0;

                        for (int i = 0; i < iconCount; i++)
                        {
                            double extent = GetNativeIconMainExtentNorm(_icons[i], horizontal);
                            double offset = 0;

                            if (i > 0)
                            {
                                cursor -= extent + ICON_SPACING_PX;
                                offset = cursor;
                            }

                            if (offset < minStartNorm) minStartNorm = offset;
                            if (offset + extent > maxEndNorm) maxEndNorm = offset + extent;
                        }
                    }
                    else
                    {
                        double cursor = 0;

                        for (int i = 0; i < iconCount; i++)
                        {
                            double extent = GetNativeIconMainExtentNorm(_icons[i], horizontal);

                            if (cursor > maxEndNorm) maxEndNorm = cursor + extent;
                            cursor += extent + ICON_SPACING_PX;
                        }
                    }
                }

                double negativeExtentNorm = -minStartNorm;
                double positiveExtentNorm = iconCount == 0 ? 0 : maxEndNorm + ICON_SPACING_PX / 2.0;
                double mainExtentNorm = negativeExtentNorm + positiveExtentNorm;
                double shortExtentNorm = horizontal
                                             ? (hasLoadingIcon ? ICON_ART_SIZE_PX * 2 : (ICON_SIZE + ICON_ART_SIZE_PX) / 2.0)
                                             : (ICON_SIZE + ICON_ART_SIZE_PX) / 2.0;
                double barWidthNorm = horizontal ? mainExtentNorm : shortExtentNorm;
                double barHeightNorm = horizontal ? shortExtentNorm : mainExtentNorm;
                barWidth = (int)Math.Ceiling(barWidthNorm * gridScale);
                barHeight = (int)Math.Ceiling(barHeightNorm * gridScale);

                if (horizontal)
                {
                    anchorOffsetX = reversed ? (int)Math.Ceiling(negativeExtentNorm * gridScale) : 0;
                    anchorOffsetY = 0;
                }
                else
                {
                    anchorOffsetX = 0;
                    anchorOffsetY = reversed ? (int)Math.Ceiling(negativeExtentNorm * gridScale) : 0;
                }
            }
            else if (horizontal)
            {
                barWidth = iconCount == 0 ? 0 : (int)Math.Ceiling(_icons.Sum(icon => icon.Width) * scale);
                barHeight = iconCount == 0 ? 0 : (int)Math.Ceiling(_icons.Max(icon => icon.Height) * scale);
                anchorOffsetX = reversed && iconCount > 0
                                    ? (int)Math.Ceiling(_icons.Skip(1).Sum(icon => icon.Width) * scale)
                                    : 0;
                anchorOffsetY = 0;
            }
            else
            {
                barWidth = iconCount == 0 ? 0 : (int)Math.Ceiling(_icons.Max(icon => icon.Width) * scale);
                barHeight = iconCount == 0 ? 0 : (int)Math.Ceiling(_icons.Sum(icon => icon.Height) * scale);
                anchorOffsetX = 0;
                anchorOffsetY = reversed && iconCount > 0
                                    ? (int)Math.Ceiling(_icons.Skip(1).Sum(icon => icon.Height) * scale)
                                    : 0;
            }

            int minX = Math.Max(0, anchorOffsetX);
            int minY = Math.Max(0, anchorOffsetY);
            int maxX = Math.Max(minX, resolution.X - (barWidth - anchorOffsetX));
            int maxY = Math.Max(minY, resolution.Y - (barHeight - anchorOffsetY));
            bool boundsChanged = minX != _minX || minY != _minY || maxX != _maxX || maxY != _maxY;

            _barWidthPx = barWidth;
            _barHeightPx = barHeight;
            _minX = minX;
            _minY = minY;
            _maxX = maxX;
            _maxY = maxY;

            if (resolution != _lastResolution || Math.Abs(scale - _lastScale) > 0.0001f)
            {
                _lastResolution = resolution;
                _lastScale = scale;
                NotifyLayoutChanged();
            }

            int x = MathHelper.Clamp(GetRequestedX(scale), minX, maxX);
            int y = MathHelper.Clamp(GetRequestedY(), minY, maxY);

            if (barWidth != _lastBarWidth || barHeight != _lastBarHeight || x != _lastX || y != _lastY || boundsChanged)
            {
                _lastBarWidth = barWidth;
                _lastBarHeight = barHeight;
                _lastX = x;
                _lastY = y;
                NotifyLayoutChanged();
            }

            ApplyLayout(x, y, scale);
        }

        // ---------------------------------------------------------------- changes from the settings view

        public void SetX(int px) => _x.Value = MathHelper.Clamp(px, MinX, MaxX);

        public void SetY(int px) => _y.Value = MathHelper.Clamp(px, MinY, MaxY);

        public void ResetToBlishDefaults()
        {
            _x.Value = FOLLOW_BLISH_DEFAULT;
            _y.Value = FOLLOW_BLISH_DEFAULT;
        }

        /// <summary>
        /// Moves the bar along the pressed axis to the next grid line in that direction.
        /// A grid tile is one native corner icon slot (30 px at Normal UI size, scaling
        /// with the UI), and both axes are aligned to the origin-based grid. The other
        /// axis is left unchanged.
        /// </summary>
        public void MoveByGrid(int stepX, int stepY)
        {
            float scale = NormalizeScale(Scale);
            float gridScale = GetGridScale(scale);

            if (stepX != 0)
            {
                int anchorX = UseNativeLayout ? 0 : GetFixedBlishDefaultBarX(scale);
                SetX(SnapToNextGridLine(X, stepX, anchorX, ICON_SIZE, gridScale));
            }
            else if (stepY != 0)
            {
                SetY(SnapToNextGridLine(Y, stepY, 0, ICON_SIZE, gridScale));
            }
        }

        private static int SnapToNextGridLine(int value, int direction, int anchorPx, int stepUi, float gridScale)
        {
            double offsetSteps = (value - anchorPx) / (stepUi * (double)gridScale);

            if (direction > 0)
            {
                long step = (long)Math.Floor(offsetSteps);
                int line = GetGridLinePx(anchorPx, stepUi, step, gridScale);

                while (line <= value)
                {
                    step++;
                    line = GetGridLinePx(anchorPx, stepUi, step, gridScale);
                }

                return line;
            }
            else
            {
                long step = (long)Math.Ceiling(offsetSteps);
                int line = GetGridLinePx(anchorPx, stepUi, step, gridScale);

                while (line >= value)
                {
                    step--;
                    line = GetGridLinePx(anchorPx, stepUi, step, gridScale);
                }

                return line;
            }
        }

        private static int GetGridLinePx(int anchorPx, int stepUi, long step, float gridScale)
        {
            return anchorPx + (int)Math.Round(stepUi * (double)gridScale * step);
        }

        private static float GetGridScale(float scale)
        {
            return NormalizeScale(scale) / NORMAL_UI_SCALE;
        }

        private static float NormalizeScale(float scale)
        {
            return scale <= 0f ? 1f : scale;
        }

        private static int GetFixedBlishDefaultBarX(float scale)
        {
            return (int)Math.Round((BLISH_DEFAULT_BAR_X + CornerIcon.LeftOffset) * NormalizeScale(scale));
        }

        private static int GetNativeDefaultBarX(float scale)
        {
            // Blish's offset approximation (300 UI px + LeftOffset) is close to a whole
            // number of native slots; round it to the native slot boundary on the origin
            // grid so the 2 px approximation offset is removed.
            double nativePitchUi = ICON_SIZE / (double)NORMAL_UI_SCALE;
            double approximateSlots = (BLISH_DEFAULT_BAR_X + CornerIcon.LeftOffset) / nativePitchUi;
            long slots = (long)Math.Round(approximateSlots, MidpointRounding.AwayFromZero);

            return (int)Math.Round(slots * ICON_SIZE * (double)GetGridScale(scale));
        }

        // ---------------------------------------------------------------- positioning

        // Runs every frame because Blish re-lays-out the bar whenever any icon is added/removed
        // or changes priority. Blish HUD (and modules such as Nexus Shim that keep setting
        // LeftOffset) can also re-run its own layout after this module's Update, so each icon's
        // Location changes are mirrored back to the desired position immediately.
        private void ApplyLayout(int x, int y, float scale)
        {
            scale = NormalizeScale(scale);
            bool horizontal = IsHorizontal;
            bool reversed = IsReversed;

            if (!UseNativeLayout)
            {
                int fixedLeft = (int)Math.Round(x / scale);
                int fixedTop  = (int)Math.Round(y / scale);

                lock (_sync)
                {
                    if (horizontal)
                    {
                        int cursor = fixedLeft;

                        for (int i = 0; i < _icons.Count; i++)
                        {
                            CornerIcon icon = _icons[i];
                            int iconLeft;

                            if (reversed && i > 0)
                            {
                                cursor -= icon.Width;
                                iconLeft = cursor;
                            }
                            else
                            {
                                iconLeft = cursor;
                                cursor += icon.Width;
                            }

                            var desired = new Point(iconLeft, fixedTop);
                            _desiredLocations[icon] = desired;
                            icon.Location = desired; // no-op if unchanged
                        }
                    }
                    else
                    {
                        int cursor = fixedTop;

                        for (int i = 0; i < _icons.Count; i++)
                        {
                            CornerIcon icon = _icons[i];
                            int iconTop;

                            if (reversed && i > 0)
                            {
                                cursor -= icon.Height;
                                iconTop = cursor;
                            }
                            else
                            {
                                iconTop = cursor;
                                cursor += icon.Height;
                            }

                            var desired = new Point(fixedLeft, iconTop);
                            _desiredLocations[icon] = desired;
                            icon.Location = desired; // no-op if unchanged
                        }
                    }
                }

                return;
            }

            float gridScale = GetGridScale(scale);
            int iconSizeUi = Math.Max(1, (int)Math.Round(ICON_ART_SIZE_PX / (double)NORMAL_UI_SCALE));
            double pitchPx = (ICON_ART_SIZE_PX + ICON_SPACING_PX) * (double)gridScale;
            double cellPx = ICON_SIZE * (double)gridScale;
            double iconPx = iconSizeUi * (double)scale;
            double padXPx = Math.Max(0.0, (pitchPx - iconPx) / 2.0);
            double padYPx = Math.Max(0.0, (cellPx - iconPx) / 2.0);

            ApplyIconVisualSize(iconSizeUi);

            lock (_sync)
            {
                double cursorNorm = 0;

                for (int i = 0; i < _icons.Count; i++)
                {
                    CornerIcon icon = _icons[i];
                    ApplyIconSize(icon, iconSizeUi);

                    double iconExtentNorm = GetNativeIconMainExtentNorm(icon, horizontal);
                    double offsetNorm;

                    if (reversed)
                    {
                        if (i == 0)
                        {
                            offsetNorm = 0;
                        }
                        else
                        {
                            cursorNorm -= iconExtentNorm + ICON_SPACING_PX;
                            offsetNorm = cursorNorm;
                        }
                    }
                    else
                    {
                        offsetNorm = cursorNorm;
                        cursorNorm += iconExtentNorm + ICON_SPACING_PX;
                    }

                    double offsetPx = offsetNorm * gridScale;
                    int uiX = horizontal
                                  ? (int)Math.Round((x + offsetPx + padXPx) / scale)
                                  : (int)Math.Round((x + padXPx) / scale);
                    int uiY = horizontal
                                  ? (int)Math.Round((y + padYPx) / scale)
                                  : (int)Math.Round((y + offsetPx + padYPx) / scale);

                    var desired = new Point(uiX, uiY);
                    _desiredLocations[icon] = desired;
                    icon.Location = desired; // no-op if unchanged
                }
            }
        }

        private static double GetNativeIconMainExtentNorm(CornerIcon icon, bool horizontal)
        {
            return horizontal || !IsLoadingIcon(icon)
                       ? ICON_ART_SIZE_PX
                       : ICON_ART_SIZE_PX * 2;
        }

        private static bool IsLoadingIcon(CornerIcon icon)
        {
            return icon != null && !string.IsNullOrEmpty(icon.LoadingMessage);
        }

        private void ApplyIconVisualSize(int iconSizeUi)
        {
            var bounds = new Rectangle(0, 0, iconSizeUi, iconSizeUi);

            if (_appliedIconBounds == bounds) return;

            try
            {
                StandardIconBoundsField?.SetValue(null, bounds);
                _appliedIconBounds = bounds;
            }
            catch
            {
                // Keep Blish's original drawing bounds if the field cannot be changed.
            }
        }

        private void ApplyIconSize(CornerIcon icon, int iconSizeUi)
        {
            if (icon == null || ControlSizeField == null) return;

            int height = !string.IsNullOrEmpty(icon.LoadingMessage) ? iconSizeUi * 2 : iconSizeUi;
            var desired = new Point(iconSizeUi, height);

            if (icon.Size == desired) return;

            try
            {
                ControlSizeField.SetValue(icon, desired);
                _resizedIcons.Add(icon);
            }
            catch
            {
                // Ignore icons whose size cannot be changed.
            }
        }

        private void RestoreIconVisualDefaults()
        {
            try
            {
                if (_appliedIconBounds != OriginalStandardIconBounds)
                {
                    StandardIconBoundsField?.SetValue(null, OriginalStandardIconBounds);
                }
            }
            catch
            {
                // Keep whatever drawing bounds Blish is currently using.
            }

            _appliedIconBounds = OriginalStandardIconBounds;

            List<CornerIcon> resized;
            lock (_sync)
            {
                resized = _resizedIcons.ToList();
                _resizedIcons.Clear();
            }

            foreach (CornerIcon icon in resized)
            {
                try
                {
                    icon.Invalidate();
                }
                catch
                {
                    // Icons may already have been disposed.
                }
            }
        }

        private void SyncLocationTracking()
        {
            lock (_sync)
            {
                var current = new HashSet<CornerIcon>(_icons);

                foreach (CornerIcon icon in _trackedLocationIcons.Where(icon => !current.Contains(icon)).ToList())
                {
                    icon.PropertyChanged -= OnIconPropertyChanged;
                    _trackedLocationIcons.Remove(icon);
                    _desiredLocations.Remove(icon);
                }

                foreach (CornerIcon icon in _icons)
                {
                    if (_trackedLocationIcons.Add(icon))
                    {
                        _desiredLocations[icon] = icon.Location;
                        icon.PropertyChanged += OnIconPropertyChanged;
                    }
                }
            }
        }

        private void OnIconPropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName != nameof(Control.Location)) return;
            if (!(sender is CornerIcon icon)) return;

            Point desired;

            lock (_sync)
            {
                if (!_started || !_desiredLocations.TryGetValue(icon, out desired)) return;
            }

            if (icon.Location != desired)
            {
                // Blish HUD (and modules such as Nexus Shim that keep setting LeftOffset) can
                // re-run the core's icon layout after our Update. Re-assert our position so
                // the bar stays where it was placed.
                icon.Location = desired;
            }
        }

        private int GetRequestedX(float scale)
        {
            if (_x.Value >= 0) return _x.Value;

            // Follow Blish HUD's own placement (native slot boundary or the original fixed offset).
            return UseNativeLayout ? GetNativeDefaultBarX(scale) : GetFixedBlishDefaultBarX(scale);
        }

        private int GetRequestedY()
        {
            return _y.Value >= 0 ? _y.Value : 0;
        }

        private void OnPositionSettingChanged(object sender, ValueChangedEventArgs<int> e)
        {
            NotifyLayoutChanged();
        }

        private void OnNativeLayoutSettingChanged(object sender, ValueChangedEventArgs<bool> e)
        {
            if (!UseNativeLayout)
            {
                RestoreIconVisualDefaults();
            }

            NotifyLayoutChanged();
        }

        private void OnDirectionSettingChanged(object sender, ValueChangedEventArgs<CornerIconDirection> e)
        {
            NotifyLayoutChanged();
        }

        private void NotifyLayoutChanged()
        {
            this.LayoutChanged?.Invoke(this, EventArgs.Empty);
        }

        private static bool SameIcons(IReadOnlyList<CornerIcon> first, IReadOnlyList<CornerIcon> second)
        {
            if (ReferenceEquals(first, second)) return true;
            if (first == null || second == null || first.Count != second.Count) return false;

            for (int i = 0; i < first.Count; i++)
            {
                if (!ReferenceEquals(first[i], second[i])) return false;
            }

            return true;
        }
    }
}
