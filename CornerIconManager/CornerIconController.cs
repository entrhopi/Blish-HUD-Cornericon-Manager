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
    /// Tracks Blish HUD's loaded <see cref="CornerIcon"/>s. Blish HUD does not expose its corner
    /// icon registry, so the registry is read from the core's private collection.
    /// </summary>
    internal sealed class CornerIconController
    {
        private static readonly Logger Logger = Logger.GetLogger<CornerIconController>();

        private readonly object _sync = new object();
        private readonly Dictionary<CornerIcon, TrackedCornerIcon> _tracked = new Dictionary<CornerIcon, TrackedCornerIcon>();

        private ObservableCollection<CornerIcon> _cornerIcons;
        private bool _started;
        private long _nextSequence;

        /// <summary>
        /// Raised when the list of corner icons changes in a way that requires the Corner Icons
        /// list to be rebuilt.
        /// </summary>
        public event EventHandler Changed;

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
        /// Returns all tracked corner icons in display order (highest priority first).
        /// </summary>
        public IReadOnlyList<CornerIcon> GetAllIcons()
        {
            lock (_sync)
            {
                return _tracked.Values
                               .OrderByDescending(tracked => tracked.Icon.Priority)
                               .ThenBy(tracked => tracked.Sequence)
                               .Select(tracked => tracked.Icon)
                               .ToList();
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
                ResolvedName = ResolveLiveName(cornerIcon)
            });
        }

        private void UntrackIconLocked(CornerIcon cornerIcon)
        {
            _tracked.Remove(cornerIcon);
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
        }
    }
}
