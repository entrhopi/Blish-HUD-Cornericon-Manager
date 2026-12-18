using Blish_HUD;
using Blish_HUD.Controls;
using Blish_HUD.Settings;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace entrhopi.CornerIconManager
{
    /// <summary>
    /// Moves the visible corner icons anywhere on the game window. The positioning logic is
    /// adapted from Arki83's CustomIconLocations module (MIT licensed).
    /// </summary>
    internal sealed class CornerIconPositioner
    {
        // Blish HUD's own default placement of the corner icon bar:
        // CornerIcon.ICON_SIZE * CornerIcon.ICON_POSITION = 30 * 10.
        private const int BLISH_DEFAULT_BAR_X = 300;

        /// <summary>
        /// Setting value that makes an axis follow Blish HUD's own placement instead of a
        /// fixed position, so the bar stays where Blish HUD puts it until it is moved.
        /// </summary>
        internal const int FOLLOW_BLISH_DEFAULT = -1;

        private readonly CornerIconController _controller;
        private readonly SettingEntry<int> _xSetting;
        private readonly SettingEntry<int> _ySetting;

        private List<CornerIcon> _icons = new List<CornerIcon>();
        private Point _lastResolution;
        private float _lastScale;
        private int _lastBarWidth;
        private int _lastBarHeight;
        private int _lastX;
        private int _lastY;
        private bool _started;

        public event EventHandler LayoutChanged;

        public CornerIconPositioner(CornerIconController controller, SettingEntry<int> xSetting, SettingEntry<int> ySetting)
        {
            _controller = controller ?? throw new ArgumentNullException(nameof(controller));
            _xSetting = xSetting ?? throw new ArgumentNullException(nameof(xSetting));
            _ySetting = ySetting ?? throw new ArgumentNullException(nameof(ySetting));
        }

        public Point Resolution => GameService.Graphics.Resolution;

        public float Scale => GameService.Graphics.UIScaleMultiplier;

        public int ActiveIconCount => _icons.Count;

        public int BarWidthPx => _icons.Count == 0 ? 0 : (int)Math.Ceiling(_icons.Sum(icon => icon.Width) * Scale);

        public int BarHeightPx => _icons.Count == 0 ? 0 : (int)Math.Ceiling(_icons.Max(icon => icon.Height) * Scale);

        public int MaxX => Math.Max(0, Resolution.X - BarWidthPx);

        public int MaxY => Math.Max(0, Resolution.Y - BarHeightPx);

        public int X => MathHelper.Clamp(GetRequestedX(), 0, MaxX);

        public int Y => MathHelper.Clamp(GetRequestedY(), 0, MaxY);

        public void Start()
        {
            if (_started) return;
            _started = true;

            _xSetting.SettingChanged += OnPositionSettingChanged;
            _ySetting.SettingChanged += OnPositionSettingChanged;
        }

        public void Shutdown()
        {
            if (!_started) return;
            _started = false;

            _xSetting.SettingChanged -= OnPositionSettingChanged;
            _ySetting.SettingChanged -= OnPositionSettingChanged;

            // Blish HUD only re-runs its own icon layout when something changes, so nudge it
            // to put every icon back where it belongs.
            CornerIcon.LeftOffset += 1;
            CornerIcon.LeftOffset -= 1;

            this.LayoutChanged = null;
        }

        /// <summary>
        /// Called each frame on the main thread. Re-reads the displayed icons, raises
        /// <see cref="LayoutChanged"/> when the measurements changed and applies the layout.
        /// </summary>
        public void Update()
        {
            if (!_started) return;

            List<CornerIcon> displayed = _controller.GetDisplayedIcons().ToList();

            bool iconsChanged = !SameIcons(displayed, _icons);
            if (iconsChanged)
            {
                _icons = displayed;
            }

            Point resolution = Resolution;
            float scale = Scale;
            int barWidth = _icons.Count == 0 ? 0 : (int)Math.Ceiling(_icons.Sum(icon => icon.Width) * scale);
            int barHeight = _icons.Count == 0 ? 0 : (int)Math.Ceiling(_icons.Max(icon => icon.Height) * scale);
            int x = MathHelper.Clamp(GetRequestedX(), 0, Math.Max(0, resolution.X - barWidth));
            int y = MathHelper.Clamp(GetRequestedY(), 0, Math.Max(0, resolution.Y - barHeight));

            bool layoutChanged = iconsChanged
                              || resolution != _lastResolution
                              || Math.Abs(scale - _lastScale) > 0.0001f
                              || barWidth != _lastBarWidth
                              || barHeight != _lastBarHeight
                              || x != _lastX
                              || y != _lastY;

            _lastResolution = resolution;
            _lastScale = scale;
            _lastBarWidth = barWidth;
            _lastBarHeight = barHeight;
            _lastX = x;
            _lastY = y;

            if (layoutChanged)
            {
                NotifyLayoutChanged();
            }

            ApplyLayout(x, y, scale);
        }

        public void SetX(int pixels)
        {
            _xSetting.Value = MathHelper.Clamp(pixels, 0, MaxX);
        }

        public void SetY(int pixels)
        {
            _ySetting.Value = MathHelper.Clamp(pixels, 0, MaxY);
        }

        public void ResetPosition()
        {
            _xSetting.Value = FOLLOW_BLISH_DEFAULT;
            _ySetting.Value = FOLLOW_BLISH_DEFAULT;
        }

        private int GetRequestedX()
        {
            if (_xSetting.Value >= 0) return _xSetting.Value;

            // Follow Blish HUD's own placement, including its dynamic LeftOffset adjustments.
            float scale = Scale <= 0f ? 1f : Scale;
            return (int)Math.Round((BLISH_DEFAULT_BAR_X + CornerIcon.LeftOffset) * scale);
        }

        private int GetRequestedY()
        {
            return _ySetting.Value >= 0 ? _ySetting.Value : 0;
        }

        private void ApplyLayout(int x, int y, float scale)
        {
            if (scale <= 0f) scale = 1f;

            int cursor = (int)Math.Round(x / scale);
            int top = (int)Math.Round(y / scale);

            foreach (CornerIcon cornerIcon in _icons)
            {
                cornerIcon.Location = new Point(cursor, top);
                cursor += cornerIcon.Width;
            }
        }

        private void OnPositionSettingChanged(object sender, ValueChangedEventArgs<int> e)
        {
            NotifyLayoutChanged();
        }

        private void NotifyLayoutChanged()
        {
            this.LayoutChanged?.Invoke(this, EventArgs.Empty);
        }

        private static bool SameIcons(IList<CornerIcon> first, IList<CornerIcon> second)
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
