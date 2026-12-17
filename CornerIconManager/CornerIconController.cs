using Blish_HUD;
using Blish_HUD.Controls;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Linq;
using System.Reflection;

namespace entrhopi.CornerIconManager
{
    /// <summary>
    /// Tracks Blish HUD's loaded <see cref="CornerIcon"/>s and applies declutter state to them.
    /// Blish HUD does not expose its corner icon registry, so the registry is read from the
    /// core's private collection.
    /// </summary>
    internal sealed class CornerIconController
    {
        private static readonly Logger Logger = Logger.GetLogger<CornerIconController>();

        private const int DECLUTTER_PRIORITY_BASE = int.MinValue;

        private readonly object _sync = new object();
        private readonly Dictionary<CornerIcon, TrackedCornerIcon> _tracked = new Dictionary<CornerIcon, TrackedCornerIcon>();

        private ObservableCollection<CornerIcon> _cornerIcons;
        private bool _started;
        private bool _declutterEnabled = true;
        private long _nextSequence;

        /// <summary>
        /// Raised when the list of corner icons changes in a way that requires the Corner Icons
        /// list to be rebuilt.
        /// </summary>
        public event EventHandler Changed;

        public bool DeclutterEnabled => _declutterEnabled;

        public void Start()
        {
            if (_started) return;
            _started = true;

            _cornerIcons = GetCornerIconsCollection();

            if (_cornerIcons == null)
            {
                Logger.Warn("Could not access Blish HUD's corner icon registry.");
                return;
            }

            ((INotifyCollectionChanged)_cornerIcons).CollectionChanged += OnCornerIconsCollectionChanged;

            List<CornerIcon> initial;

            lock (_cornerIcons)
            {
                initial = _cornerIcons.ToList();
            }

            lock (_sync)
            {
                foreach (CornerIcon cornerIcon in initial)
                {
                    TrackIconLocked(cornerIcon);
                }
            }

            NotifyChanged();
        }

        public void Shutdown()
        {
            if (!_started) return;
            _started = false;

            if (_cornerIcons != null)
            {
                ((INotifyCollectionChanged)_cornerIcons).CollectionChanged -= OnCornerIconsCollectionChanged;
            }

            lock (_sync)
            {
                foreach (CornerIcon cornerIcon in _tracked.Keys.ToList())
                {
                    UntrackIconLocked(cornerIcon);
                }
            }

            this.Changed = null;
        }

        /// <summary>
        /// Called each frame on the main thread. Makes sure decluttered icons stay hidden when
        /// the core's dynamic HUD handling tries to show them again.
        /// </summary>
        public void Update()
        {
            if (!_started) return;

            List<TrackedCornerIcon> snapshot;

            lock (_sync)
            {
                snapshot = _tracked.Values.ToList();
            }

            foreach (TrackedCornerIcon tracked in snapshot)
            {
                if (tracked.Exempt) continue;

                if (tracked.Decluttered && _declutterEnabled)
                {
                    tracked.HiddenByDeclutter = true;

                    if (tracked.Icon.Visible)
                    {
                        tracked.Icon.Visible = false;
                    }
                }
            }
        }

        /// <summary>
        /// Returns all tracked corner icons in display order: exempt icons first, then by
        /// effective order. Decluttering an icon does not change its position in the list.
        /// </summary>
        public IReadOnlyList<CornerIcon> GetAllIcons()
        {
            lock (_sync)
            {
                return _tracked.Values
                               .OrderByDescending(tracked => tracked.Exempt)
                               .ThenByDescending(GetListSortPriority)
                               .ThenBy(tracked => tracked.Sequence)
                               .Select(tracked => tracked.Icon)
                               .ToList();
            }
        }

        public bool IsExempt(CornerIcon cornerIcon)
        {
            lock (_sync)
            {
                return _tracked.TryGetValue(cornerIcon, out TrackedCornerIcon tracked) && tracked.Exempt;
            }
        }

        public bool IsDecluttered(CornerIcon cornerIcon)
        {
            lock (_sync)
            {
                return _tracked.TryGetValue(cornerIcon, out TrackedCornerIcon tracked) && tracked.Decluttered;
            }
        }

        public string GetName(CornerIcon cornerIcon)
        {
            lock (_sync)
            {
                if (_tracked.TryGetValue(cornerIcon, out TrackedCornerIcon tracked))
                {
                    string liveName = ResolveLiveName(cornerIcon);

                    if (!string.IsNullOrEmpty(liveName))
                    {
                        tracked.ResolvedName = liveName;
                        return liveName;
                    }

                    return tracked.ResolvedName;
                }
            }

            return ResolveLiveName(cornerIcon);
        }

        public void SetDecluttered(CornerIcon cornerIcon, bool decluttered)
        {
            TrackedCornerIcon tracked;

            lock (_sync)
            {
                if (!_tracked.TryGetValue(cornerIcon, out tracked)) return;
            }

            if (tracked.Exempt) return;

            string liveName = ResolveLiveName(cornerIcon);

            if (!string.IsNullOrEmpty(liveName))
            {
                tracked.ResolvedName = liveName;
            }

            if (tracked.Decluttered == decluttered) return;

            tracked.Decluttered = decluttered;
            ApplyIconState(tracked);
        }

        public void ToggleDeclutterEnabled()
        {
            SetDeclutterEnabled(!_declutterEnabled);
        }

        public void SetDeclutterEnabled(bool enabled)
        {
            if (_declutterEnabled == enabled) return;

            _declutterEnabled = enabled;

            List<TrackedCornerIcon> snapshot;

            lock (_sync)
            {
                snapshot = _tracked.Values.ToList();
            }

            foreach (TrackedCornerIcon tracked in snapshot)
            {
                if (tracked.Exempt || !tracked.Decluttered) continue;

                ApplyIconState(tracked);
            }
        }

        /// <summary>
        /// The name used to identify a <see cref="CornerIcon"/>. Prefers
        /// <see cref="CornerIcon.IconName"/> and falls back to
        /// <see cref="Control.BasicTooltipText"/>, since some modules only provide the name
        /// through the tooltip.
        /// </summary>
        private static string ResolveLiveName(CornerIcon cornerIcon)
        {
            if (cornerIcon == null) return null;

            string name = !string.IsNullOrWhiteSpace(cornerIcon.IconName)
                              ? cornerIcon.IconName
                              : cornerIcon.BasicTooltipText;

            return name?.Split('\n')
                        .Select(line => line.Trim())
                        .FirstOrDefault(line => line.Length > 0);
        }

        private static ObservableCollection<CornerIcon> GetCornerIconsCollection()
        {
            try
            {
                const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic;

                PropertyInfo property = typeof(CornerIcon).GetProperty("CornerIcons", flags);

                if (property?.GetValue(null) is ObservableCollection<CornerIcon> fromProperty)
                {
                    return fromProperty;
                }

                FieldInfo field = typeof(CornerIcon).GetField("<CornerIcons>k__BackingField", flags);
                return field?.GetValue(null) as ObservableCollection<CornerIcon>;
            }
            catch (Exception ex)
            {
                Logger.Warn(ex, "Failed to access Blish HUD's corner icon registry.");
                return null;
            }
        }

        private void OnCornerIconsCollectionChanged(object sender, NotifyCollectionChangedEventArgs e)
        {
            bool changed = false;

            lock (_sync)
            {
                switch (e.Action)
                {
                    case NotifyCollectionChangedAction.Add:
                        if (e.NewItems != null)
                        {
                            foreach (CornerIcon cornerIcon in e.NewItems)
                            {
                                if (cornerIcon != null && !_tracked.ContainsKey(cornerIcon))
                                {
                                    TrackIconLocked(cornerIcon);
                                    changed = true;
                                }
                            }
                        }
                        break;

                    case NotifyCollectionChangedAction.Remove:
                        if (e.OldItems != null)
                        {
                            foreach (CornerIcon cornerIcon in e.OldItems)
                            {
                                if (cornerIcon != null && _tracked.ContainsKey(cornerIcon))
                                {
                                    UntrackIconLocked(cornerIcon);
                                    changed = true;
                                }
                            }
                        }
                        break;

                    default:
                        changed = ReconcileWithCollectionLocked();
                        break;
                }
            }

            if (changed)
            {
                NotifyChanged();
            }
        }

        private bool ReconcileWithCollectionLocked()
        {
            bool changed = false;
            HashSet<CornerIcon> current;

            lock (_cornerIcons)
            {
                current = new HashSet<CornerIcon>(_cornerIcons);
            }

            foreach (CornerIcon cornerIcon in _tracked.Keys.Where(icon => !current.Contains(icon)).ToList())
            {
                UntrackIconLocked(cornerIcon);
                changed = true;
            }

            foreach (CornerIcon cornerIcon in current)
            {
                if (!_tracked.ContainsKey(cornerIcon))
                {
                    TrackIconLocked(cornerIcon);
                    changed = true;
                }
            }

            return changed;
        }

        private void TrackIconLocked(CornerIcon cornerIcon)
        {
            if (_tracked.ContainsKey(cornerIcon)) return;

            _tracked.Add(cornerIcon, new TrackedCornerIcon
            {
                Icon = cornerIcon,
                Sequence = _nextSequence++,
                ResolvedName = ResolveLiveName(cornerIcon),
                Exempt = IsExemptIcon(cornerIcon)
            });
        }

        private static bool IsExemptIcon(CornerIcon cornerIcon)
        {
            CornerIcon blishMenuIcon = GameService.Overlay?.BlishMenuIcon;

            if (blishMenuIcon != null)
            {
                return ReferenceEquals(cornerIcon, blishMenuIcon);
            }

            return cornerIcon.Priority == int.MaxValue;
        }

        private void UntrackIconLocked(CornerIcon cornerIcon)
        {
            _tracked.Remove(cornerIcon);
        }

        private void ApplyIconState(TrackedCornerIcon tracked)
        {
            if (tracked.Exempt) return;

            ApplyEffectivePriority(tracked);
            ApplyEffectiveVisibility(tracked);
        }

        private int? GetEffectivePriority(TrackedCornerIcon tracked)
        {
            if (_declutterEnabled && tracked.Decluttered)
            {
                // Decluttered icons are moved behind every visible icon so the remaining icons
                // still occupy contiguous slots in the corner icon bar.
                return DECLUTTER_PRIORITY_BASE + (int)tracked.Sequence;
            }

            return null;
        }

        private void ApplyEffectivePriority(TrackedCornerIcon tracked)
        {
            int? effectivePriority = GetEffectivePriority(tracked);

            if (effectivePriority.HasValue)
            {
                if (!tracked.OriginalPriority.HasValue)
                {
                    tracked.OriginalPriority = tracked.Icon.Priority;
                }

                int priority = effectivePriority.Value;

                if (!tracked.AppliedPriority.HasValue
                 || tracked.AppliedPriority.Value != priority
                 || tracked.Icon.Priority != priority)
                {
                    SetIconPriority(tracked, priority);
                }
            }
            else if (tracked.AppliedPriority.HasValue)
            {
                int restorePriority = tracked.OriginalPriority ?? tracked.Icon.Priority;

                SetIconPriority(tracked, restorePriority);
                tracked.AppliedPriority = null;
                tracked.OriginalPriority = null;
            }
        }

        private static void SetIconPriority(TrackedCornerIcon tracked, int priority)
        {
            tracked.AppliedPriority = priority;
            tracked.SuppressPriorityChange = true;

            try
            {
                tracked.Icon.Priority = priority;
            }
            finally
            {
                tracked.SuppressPriorityChange = false;
            }
        }

        private void ApplyEffectiveVisibility(TrackedCornerIcon tracked)
        {
            bool shouldHide = tracked.Decluttered && _declutterEnabled;

            if (shouldHide)
            {
                tracked.HiddenByDeclutter = true;

                if (tracked.Icon.Visible)
                {
                    tracked.Icon.Visible = false;
                }
            }
            else if (tracked.HiddenByDeclutter)
            {
                tracked.HiddenByDeclutter = false;
                tracked.Icon.Visible = tracked.Icon.DynamicHide;
            }
        }

        private int GetListSortPriority(TrackedCornerIcon tracked)
        {
            if (tracked.OriginalPriority.HasValue) return tracked.OriginalPriority.Value;
            return tracked.Icon.Priority;
        }

        private void NotifyChanged()
        {
            this.Changed?.Invoke(this, EventArgs.Empty);
        }

        private sealed class TrackedCornerIcon
        {
            public CornerIcon Icon;
            public long Sequence;
            public string ResolvedName;
            public bool Exempt;
            public bool Decluttered;
            public bool HiddenByDeclutter;
            public bool SuppressPriorityChange;
            public int? OriginalPriority;
            public int? AppliedPriority;
        }
    }
}
