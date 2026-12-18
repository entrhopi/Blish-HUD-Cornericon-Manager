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
        // Blish's own default placement of the bar is ICON_SIZE * ICON_POSITION.
        private const int FALLBACK_BLISH_DEFAULT_BAR_X = 300;

        private static readonly int BLISH_DEFAULT_BAR_X = ResolveBlishDefaultBarX();

        private static int ResolveBlishDefaultBarX()
        {
            try
            {
                const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic;

                FieldInfo iconSizeField     = typeof(CornerIcon).GetField("ICON_SIZE", flags);
                FieldInfo iconPositionField = typeof(CornerIcon).GetField("ICON_POSITION", flags);

                if (iconSizeField?.GetValue(null) is int iconSize
                 && iconPositionField?.GetValue(null) is int iconPosition
                 && iconSize > 0
                 && iconPosition > 0)
                {
                    return iconSize * iconPosition;
                }
            }
            catch
            {
                // Use the fallback when the core constants cannot be read.
            }

            return FALLBACK_BLISH_DEFAULT_BAR_X;
        }

        /// <summary>
        /// Setting value that makes an axis follow Blish HUD's own placement instead of a
        /// fixed position, so the bar stays where Blish HUD puts it until it is moved.
        /// </summary>
        internal const int FOLLOW_BLISH_DEFAULT = -1;

        /// <summary>
        /// Distance in game-window pixels the corner icon bar moves per step from the
        /// directional control pad.
        /// </summary>
        internal const int MOVE_STEP_PX = 30;

        private readonly CornerIconController _controller;
        private readonly SettingEntry<int>    _x; // pixels from the left edge of the game window
        private readonly SettingEntry<int>    _y; // pixels from the top edge of the game window

        private readonly object                        _sync = new object();
        private readonly Dictionary<CornerIcon, Point> _desiredLocations = new Dictionary<CornerIcon, Point>();
        private readonly HashSet<CornerIcon>           _trackedLocationIcons = new HashSet<CornerIcon>();

        private IReadOnlyList<CornerIcon> _icons = Array.Empty<CornerIcon>();
        private bool                     _started;
        private Point                    _lastResolution;
        private float                    _lastScale;
        private int                      _lastBarWidth;
        private int                      _lastBarHeight;
        private int                      _lastX;
        private int                      _lastY;
        private int                      _barWidthPx;
        private int                      _barHeightPx;
        private int                      _maxX;
        private int                      _maxY;

        public event EventHandler LayoutChanged;

        public CornerIconPositioner(CornerIconController controller, SettingEntry<int> x, SettingEntry<int> y)
        {
            _controller = controller ?? throw new ArgumentNullException(nameof(controller));
            _x = x ?? throw new ArgumentNullException(nameof(x));
            _y = y ?? throw new ArgumentNullException(nameof(y));
        }

        // ---------------------------------------------------------------- measurements

        public Point Resolution => GameService.Graphics.Resolution;
        public float Scale => GameService.Graphics.UIScaleMultiplier;
        public int ActiveIconCount => _icons.Count;
        public int BarWidthPx  => _barWidthPx;
        public int BarHeightPx => _barHeightPx;
        public int MaxX => _maxX;
        public int MaxY => _maxY;
        public int X => MathHelper.Clamp(GetRequestedX(Scale), 0, _maxX);
        public int Y => MathHelper.Clamp(GetRequestedY(), 0, _maxY);

        // ---------------------------------------------------------------- lifecycle

        public void Start()
        {
            if (_started) return;
            _started = true;

            Point resolution = Resolution;
            _maxX = resolution.X;
            _maxY = resolution.Y;

            _x.SettingChanged += OnPositionSettingChanged;
            _y.SettingChanged += OnPositionSettingChanged;
        }

        public void Shutdown()
        {
            if (!_started) return;
            _started = false;

            _x.SettingChanged -= OnPositionSettingChanged;
            _y.SettingChanged -= OnPositionSettingChanged;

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
            Point resolution = Resolution;
            float scale = Scale;
            int barWidth = _icons.Count == 0 ? 0 : (int)Math.Ceiling(_icons.Sum(icon => icon.Width) * scale);
            int barHeight = _icons.Count == 0 ? 0 : (int)Math.Ceiling(_icons.Max(icon => icon.Height) * scale);
            int maxX = Math.Max(0, resolution.X - barWidth);
            int maxY = Math.Max(0, resolution.Y - barHeight);

            _barWidthPx = barWidth;
            _barHeightPx = barHeight;
            _maxX = maxX;
            _maxY = maxY;

            if (resolution != _lastResolution || Math.Abs(scale - _lastScale) > 0.0001f)
            {
                _lastResolution = resolution;
                _lastScale = scale;
                NotifyLayoutChanged();
            }

            int x = MathHelper.Clamp(GetRequestedX(scale), 0, maxX);
            int y = MathHelper.Clamp(GetRequestedY(), 0, maxY);

            if (barWidth != _lastBarWidth || barHeight != _lastBarHeight || x != _lastX || y != _lastY)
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

        public void SetX(int px) => _x.Value = MathHelper.Clamp(px, 0, MaxX);

        public void SetY(int px) => _y.Value = MathHelper.Clamp(px, 0, MaxY);

        public void ResetToBlishDefaults()
        {
            _x.Value = FOLLOW_BLISH_DEFAULT;
            _y.Value = FOLLOW_BLISH_DEFAULT;
        }

        /// <summary>
        /// Moves the bar along the pressed axis to the next grid line (multiples of
        /// <see cref="MOVE_STEP_PX"/> measured from the top-left corner of the game window)
        /// in that direction. The other axis is left unchanged.
        /// </summary>
        public void MoveByGrid(int stepX, int stepY)
        {
            if (stepX != 0)
            {
                SetX(SnapToNextGridLine(X, stepX));
            }
            else if (stepY != 0)
            {
                SetY(SnapToNextGridLine(Y, stepY));
            }
        }

        private static int SnapToNextGridLine(int value, int direction)
        {
            int remainder = value % MOVE_STEP_PX;

            if (direction > 0)
            {
                return remainder == 0
                           ? value + MOVE_STEP_PX
                           : value + (MOVE_STEP_PX - remainder);
            }

            return remainder == 0
                       ? value - MOVE_STEP_PX
                       : value - remainder;
        }

        // ---------------------------------------------------------------- positioning

        // Runs every frame because Blish re-lays-out the bar whenever any icon is added/removed
        // or changes priority. Blish HUD (and modules such as Nexus Shim that keep setting
        // LeftOffset) can also re-run its own layout after this module's Update, so each icon's
        // Location changes are mirrored back to the desired position immediately.
        private void ApplyLayout(int x, int y, float scale)
        {
            if (scale <= 0f) scale = 1f;

            int cursor = (int)Math.Round(x / scale);
            int top    = (int)Math.Round(y / scale);

            lock (_sync)
            {
                foreach (CornerIcon icon in _icons)
                {
                    var desired = new Point(cursor, top);
                    _desiredLocations[icon] = desired;
                    icon.Location = desired; // no-op if unchanged
                    cursor += icon.Width;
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

            // Follow Blish HUD's own placement (including its dynamic LeftOffset adjustments).
            return (int)Math.Round((BLISH_DEFAULT_BAR_X + CornerIcon.LeftOffset) * (scale <= 0f ? 1f : scale));
        }

        private int GetRequestedY()
        {
            return _y.Value >= 0 ? _y.Value : 0;
        }

        private void OnPositionSettingChanged(object sender, ValueChangedEventArgs<int> e)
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
