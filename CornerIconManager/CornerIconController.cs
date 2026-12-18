using Blish_HUD;
using Blish_HUD.Controls;
using Blish_HUD.Settings;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Linq;
using System.Reflection;

namespace entrhopi.CornerIconManager
{
    /// <summary>
    /// Tracks Blish HUD's loaded <see cref="CornerIcon"/>s and applies the module's ordering and
    /// declutter state to them. This replicates the core changes from Blish HUD PR #1077 from a module.
    /// </summary>
    /// <remarks>
    /// Blish HUD does not expose its corner icon registry or hooks for reordering and decluttering
    /// corner icons. To replicate the behavior without modifying the core, the controller reads the
    /// core's corner icon collection and applies the effective order through each icon's
    /// <see cref="CornerIcon.Priority"/> and hides decluttered icons through <see cref="Control.Visible"/>.
    /// Original priorities are restored whenever an override is removed (reset, module unload).
    /// </remarks>
    internal sealed class CornerIconController
    {
        private static readonly Logger Logger = Logger.GetLogger<CornerIconController>();

        private const int ORDER_PRIORITY_BASE = int.MaxValue - 100;
        private const int ORDER_PRIORITY_STEP = 10;
        private const int DECLUTTER_PRIORITY_BASE = int.MinValue;

        private readonly object _sync = new object();

        private readonly SettingEntry<string[]> _declutteredSetting;
        private readonly SettingEntry<string[]> _orderSetting;

        private readonly Dictionary<CornerIcon, TrackedCornerIcon> _tracked = new Dictionary<CornerIcon, TrackedCornerIcon>();
        private readonly HashSet<CornerIcon> _pendingIcons = new HashSet<CornerIcon>();

        private ObservableCollection<CornerIcon> _cornerIcons;
        private List<CornerIcon> _displayedIcons;
        private bool _pollingFallback;
        private bool _started;
        private bool _declutterEnabled = true;
        private long _nextSequence;
        private int _nextUnsavedOrderIndex;

        /// <summary>
        /// Raised when the list of corner icons or their order or declutter state changes in a way
        /// that requires the Corner Icons list to be rebuilt.
        /// </summary>
        public event EventHandler Changed;

        public bool DeclutterEnabled => _declutterEnabled;

        public CornerIconController(SettingEntry<string[]> declutteredSetting, SettingEntry<string[]> orderSetting)
        {
            _declutteredSetting = declutteredSetting ?? throw new ArgumentNullException(nameof(declutteredSetting));
            _orderSetting = orderSetting ?? throw new ArgumentNullException(nameof(orderSetting));
        }

        #region Lifecycle

        public void Start()
        {
            if (_started) return;
            _started = true;

            _cornerIcons = GetCornerIconsCollection();

            if (_cornerIcons != null)
            {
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
            }
            else
            {
                Logger.Warn("Could not access Blish HUD's corner icon registry. Falling back to scanning the sprite screen for corner icons.");
                _pollingFallback = true;
                PollCornerIconsFromSpriteScreen();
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

            List<TrackedCornerIcon> snapshot;

            lock (_sync)
            {
                snapshot = _tracked.Values.ToList();

                foreach (CornerIcon cornerIcon in _tracked.Keys.ToList())
                {
                    UntrackIconLocked(cornerIcon);
                }

                InvalidateDisplayedIconsLocked();
            }

            foreach (TrackedCornerIcon tracked in snapshot)
            {
                if (tracked.Exempt) continue;

                if (tracked.HiddenByDeclutter)
                {
                    tracked.HiddenByDeclutter = false;
                    tracked.Icon.Visible = tracked.Icon.DynamicHide;
                }

                if (tracked.AppliedPriority.HasValue)
                {
                    int restorePriority = tracked.OriginalPriority ?? tracked.Icon.Priority;
                    SetIconPriority(tracked, restorePriority);
                    tracked.AppliedPriority = null;
                    tracked.OriginalPriority = null;
                }
            }

            this.Changed = null;
        }

        /// <summary>
        /// Called each frame on the main thread. Applies persisted state to icons that were missing
        /// a usable name when they were first seen, re-applies overridden priorities if another
        /// module changed them, and makes sure decluttered icons stay hidden.
        /// </summary>
        public void Update()
        {
            if (!_started) return;

            if (_pollingFallback)
            {
                PollCornerIconsFromSpriteScreen();
            }

            List<CornerIcon> pendingSnapshot;
            List<TrackedCornerIcon> trackedSnapshot;

            lock (_sync)
            {
                pendingSnapshot = _pendingIcons.ToList();
                trackedSnapshot = _tracked.Values.OrderBy(tracked => tracked.Sequence).ToList();
            }

            bool changed = false;

            foreach (CornerIcon pendingIcon in pendingSnapshot)
            {
                TrackedCornerIcon tracked;

                lock (_sync)
                {
                    if (!_tracked.TryGetValue(pendingIcon, out tracked)) continue;

                    if (tracked.StateApplied)
                    {
                        _pendingIcons.Remove(pendingIcon);
                        continue;
                    }
                }

                if (tracked.Exempt)
                {
                    tracked.StateApplied = true;

                    lock (_sync)
                    {
                        _pendingIcons.Remove(pendingIcon);
                    }

                    continue;
                }

                if (!TryResolveName(tracked)) continue;

                ApplyLoadedState(tracked);

                lock (_sync)
                {
                    _pendingIcons.Remove(pendingIcon);
                }

                changed = true;
            }

            foreach (TrackedCornerIcon tracked in trackedSnapshot)
            {
                if (tracked.Exempt || tracked.Untracked) continue;

                if (tracked.NeedsPriorityReapply)
                {
                    tracked.NeedsPriorityReapply = false;
                    ApplyEffectivePriority(tracked);
                }

                if (tracked.Decluttered && _declutterEnabled)
                {
                    tracked.HiddenByDeclutter = true;

                    // Core's DynamicHide tween sets Visible = true when the dynamic HUD
                    // shows corner icons again. Decluttered icons have to stay hidden.
                    if (tracked.Icon.Visible)
                    {
                        tracked.Icon.Visible = false;
                    }
                }
            }

            if (changed)
            {
                NotifyChanged();
            }
        }

        #endregion

        #region API used by the view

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

        /// <summary>
        /// Returns all tracked corner icons in list order: exempt icons first, then by effective
        /// order. Decluttering an icon does not change its position in the list.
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

        /// <summary>
        /// Returns the corner icons that currently occupy a slot in the bar, in display order.
        /// Decluttered icons that are currently hidden are excluded. The returned list is cached
        /// and must not be modified.
        /// </summary>
        public IReadOnlyList<CornerIcon> GetDisplayedIcons()
        {
            lock (_sync)
            {
                if (_displayedIcons == null)
                {
                    _displayedIcons = _tracked.Values
                                              .Where(tracked => !(tracked.Decluttered && _declutterEnabled))
                                              .OrderByDescending(tracked => tracked.Exempt)
                                              .ThenByDescending(GetListSortPriority)
                                              .ThenBy(tracked => tracked.Sequence)
                                              .Select(tracked => tracked.Icon)
                                              .ToList();
                }

                return _displayedIcons;
            }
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

            StoreDeclutterState(tracked);
            ApplyIconState(tracked);

            lock (_sync)
            {
                InvalidateDisplayedIconsLocked();
            }
        }

        public void MoveCornerIcon(CornerIcon cornerIcon, int offset)
        {
            List<CornerIcon> orderedIcons = GetAllIcons().Where(icon => !IsExempt(icon)).ToList();
            int index = orderedIcons.IndexOf(cornerIcon);
            int newIndex = index + offset;

            if (index < 0 || newIndex < 0 || newIndex >= orderedIcons.Count) return;

            CornerIcon swappedIcon = orderedIcons[newIndex];
            orderedIcons[newIndex] = orderedIcons[index];
            orderedIcons[index] = swappedIcon;

            ApplyCornerIconOrder(orderedIcons);
            NotifyChanged();
        }

        public void ResetToDefaults()
        {
            _declutteredSetting.Value = Array.Empty<string>();
            _orderSetting.Value = Array.Empty<string>();
            _nextUnsavedOrderIndex = 0;

            List<TrackedCornerIcon> snapshot;

            lock (_sync)
            {
                snapshot = _tracked.Values.ToList();
            }

            foreach (TrackedCornerIcon tracked in snapshot)
            {
                if (tracked.Exempt) continue;

                tracked.Decluttered = false;
                tracked.OrderPriority = null;
                ApplyIconState(tracked);
            }

            lock (_sync)
            {
                InvalidateDisplayedIconsLocked();
            }

            NotifyChanged();
        }

        public void ToggleDeclutterEnabled()
        {
            SetDeclutterEnabled(!_declutterEnabled);
        }

        public void SetDeclutterEnabled(bool enabled)
        {
            if (_declutterEnabled == enabled) return;

            List<TrackedCornerIcon> snapshot;

            lock (_sync)
            {
                _declutterEnabled = enabled;
                InvalidateDisplayedIconsLocked();
                snapshot = _tracked.Values.ToList();
            }

            foreach (TrackedCornerIcon tracked in snapshot)
            {
                if (tracked.Exempt || !tracked.Decluttered) continue;

                ApplyIconState(tracked);
            }
        }

        /// <summary>Forces the Corner Icons list to rebuild (for example after a locale change).</summary>
        public void RequestRefresh()
        {
            NotifyChanged();
        }

        #endregion

        #region Tracking corner icons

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

        private void PollCornerIconsFromSpriteScreen()
        {
            List<CornerIcon> children;

            try
            {
                children = GameService.Graphics.SpriteScreen.GetChildrenOfType<CornerIcon>().ToList();
            }
            catch (Exception ex)
            {
                Logger.Debug(ex, "Failed to scan the sprite screen for corner icons.");
                return;
            }

            bool changed = false;

            lock (_sync)
            {
                var current = new HashSet<CornerIcon>(children);

                foreach (CornerIcon cornerIcon in _tracked.Keys.Where(icon => !current.Contains(icon)).ToList())
                {
                    UntrackIconLocked(cornerIcon);
                    changed = true;
                }

                foreach (CornerIcon cornerIcon in children)
                {
                    if (!_tracked.ContainsKey(cornerIcon))
                    {
                        TrackIconLocked(cornerIcon);
                        changed = true;
                    }
                }
            }

            if (changed)
            {
                NotifyChanged();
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

            if (_cornerIcons != null)
            {
                lock (_cornerIcons)
                {
                    current = new HashSet<CornerIcon>(_cornerIcons);
                }
            }
            else
            {
                current = new HashSet<CornerIcon>(GameService.Graphics.SpriteScreen.GetChildrenOfType<CornerIcon>());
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

            var tracked = new TrackedCornerIcon
            {
                Icon = cornerIcon,
                Sequence = _nextSequence++,
                Exempt = IsExemptIcon(cornerIcon),
                ResolvedName = ResolveLiveName(cornerIcon)
            };

            _tracked.Add(cornerIcon, tracked);
            InvalidateDisplayedIconsLocked();

            cornerIcon.PropertyChanged += OnCornerIconPropertyChanged;
            cornerIcon.Disposed += OnCornerIconDisposed;

            if (tracked.Exempt)
            {
                tracked.StateApplied = true;
            }
            else
            {
                _pendingIcons.Add(cornerIcon);
            }
        }

        private void UntrackIconLocked(CornerIcon cornerIcon)
        {
            if (!_tracked.TryGetValue(cornerIcon, out TrackedCornerIcon tracked)) return;

            _tracked.Remove(cornerIcon);
            _pendingIcons.Remove(cornerIcon);
            InvalidateDisplayedIconsLocked();

            cornerIcon.PropertyChanged -= OnCornerIconPropertyChanged;
            cornerIcon.Disposed -= OnCornerIconDisposed;

            tracked.Untracked = true;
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

        private void OnCornerIconDisposed(object sender, EventArgs e)
        {
            if (!(sender is CornerIcon cornerIcon)) return;

            bool changed;

            lock (_sync)
            {
                changed = _tracked.ContainsKey(cornerIcon);
                UntrackIconLocked(cornerIcon);
            }

            if (changed)
            {
                NotifyChanged();
            }
        }

        private void OnCornerIconPropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (!(sender is CornerIcon cornerIcon)) return;

            if (e.PropertyName == nameof(CornerIcon.IconName) || e.PropertyName == nameof(Control.BasicTooltipText))
            {
                bool changed = false;

                lock (_sync)
                {
                    if (!_tracked.TryGetValue(cornerIcon, out TrackedCornerIcon tracked)) return;

                    string liveName = ResolveLiveName(cornerIcon);

                    if (!string.IsNullOrEmpty(liveName) && !string.Equals(liveName, tracked.ResolvedName, StringComparison.Ordinal))
                    {
                        tracked.ResolvedName = liveName;
                        changed = true;
                    }

                    if (!tracked.StateApplied)
                    {
                        _pendingIcons.Add(cornerIcon);
                    }
                }

                if (changed)
                {
                    NotifyChanged();
                }
            }
            else if (e.PropertyName == nameof(CornerIcon.Priority))
            {
                lock (_sync)
                {
                    if (!_tracked.TryGetValue(cornerIcon, out TrackedCornerIcon tracked)) return;
                    if (tracked.Exempt || tracked.SuppressPriorityChange) return;

                    // The icon's own priority participates in the list sort order until a module
                    // order is stored, so an external priority change can reorder displayed icons.
                    InvalidateDisplayedIconsLocked();

                    int currentPriority = cornerIcon.Priority;

                    if (tracked.AppliedPriority.HasValue)
                    {
                        if (currentPriority == tracked.AppliedPriority.Value) return;

                        // Another module changed the icon's priority while we are overriding it.
                        // Remember the new priority as the icon's own priority and re-assert ours
                        // on the next main-thread update.
                        tracked.OriginalPriority = currentPriority;
                        tracked.NeedsPriorityReapply = true;
                    }
                }
            }
            else if (e.PropertyName == nameof(CornerIcon.Icon))
            {
                // Priority falls back to the icon texture's hash code when no priority has been
                // assigned, so swapping the texture can change the displayed order.
                lock (_sync)
                {
                    if (_tracked.ContainsKey(cornerIcon))
                    {
                        InvalidateDisplayedIconsLocked();
                    }
                }
            }
            else if (e.PropertyName == nameof(Control.Visible))
            {
                bool hideIcon = false;

                lock (_sync)
                {
                    if (!_tracked.TryGetValue(cornerIcon, out TrackedCornerIcon tracked)) return;

                    if (!tracked.Exempt && tracked.Decluttered && _declutterEnabled && cornerIcon.Visible)
                    {
                        tracked.HiddenByDeclutter = true;
                        hideIcon = true;
                    }
                }

                if (hideIcon)
                {
                    // Core's DynamicHide tween sets Visible = true when the dynamic HUD wants to show
                    // the menu bar again. Re-hide right away so decluttered icons never flash.
                    cornerIcon.Visible = false;
                }
            }
        }

        #endregion

        #region Applying state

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

        private static bool TryResolveName(TrackedCornerIcon tracked)
        {
            string liveName = ResolveLiveName(tracked.Icon);

            if (!string.IsNullOrEmpty(liveName))
            {
                tracked.ResolvedName = liveName;
            }

            return !string.IsNullOrEmpty(tracked.ResolvedName);
        }

        private void ApplyLoadedState(TrackedCornerIcon tracked)
        {
            tracked.StateApplied = true;

            string name = tracked.ResolvedName;

            if (string.IsNullOrWhiteSpace(name)) return;

            string[] declutteredCornerIcons = _declutteredSetting.Value;

            if (declutteredCornerIcons != null
             && declutteredCornerIcons.Contains(name, StringComparer.OrdinalIgnoreCase))
            {
                tracked.Decluttered = true;
            }

            string[] cornerIconOrder = _orderSetting.Value;

            if (cornerIconOrder != null && cornerIconOrder.Length > 0)
            {
                int orderIndex = Array.FindIndex(cornerIconOrder, orderedName => string.Equals(orderedName, name, StringComparison.OrdinalIgnoreCase));

                if (orderIndex < 0)
                {
                    // Icons that were not part of the saved order are appended after the known ones.
                    orderIndex = cornerIconOrder.Length + _nextUnsavedOrderIndex++;
                }

                tracked.OrderPriority = ORDER_PRIORITY_BASE - orderIndex * ORDER_PRIORITY_STEP;
            }

            ApplyIconState(tracked);

            lock (_sync)
            {
                InvalidateDisplayedIconsLocked();
            }
        }

        private void ApplyCornerIconOrder(IList<CornerIcon> orderedCornerIcons)
        {
            var orderedNames = new List<string>();

            for (int i = 0; i < orderedCornerIcons.Count; i++)
            {
                CornerIcon cornerIcon = orderedCornerIcons[i];
                TrackedCornerIcon tracked;

                lock (_sync)
                {
                    if (!_tracked.TryGetValue(cornerIcon, out tracked)) continue;
                }

                if (tracked.Exempt) continue;

                tracked.OrderPriority = ORDER_PRIORITY_BASE - i * ORDER_PRIORITY_STEP;

                string liveName = ResolveLiveName(cornerIcon);

                if (!string.IsNullOrEmpty(liveName))
                {
                    tracked.ResolvedName = liveName;
                }

                if (!string.IsNullOrWhiteSpace(tracked.ResolvedName))
                {
                    orderedNames.Add(tracked.ResolvedName);
                }

                ApplyIconState(tracked);
            }

            lock (_sync)
            {
                InvalidateDisplayedIconsLocked();
            }

            _orderSetting.Value = orderedNames.ToArray();
        }

        private void ApplyIconState(TrackedCornerIcon tracked)
        {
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

            if (tracked.OrderPriority.HasValue)
            {
                return tracked.OrderPriority.Value;
            }

            return null;
        }

        private void ApplyEffectivePriority(TrackedCornerIcon tracked)
        {
            if (tracked.Exempt) return;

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
            if (tracked.Exempt) return;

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

        private void StoreDeclutterState(TrackedCornerIcon tracked)
        {
            if (tracked.Exempt) return;

            string name = tracked.ResolvedName;

            if (string.IsNullOrWhiteSpace(name)) return;

            string[] declutteredCornerIcons = _declutteredSetting.Value ?? Array.Empty<string>();

            bool isStored = declutteredCornerIcons.Contains(name, StringComparer.OrdinalIgnoreCase);

            if (tracked.Decluttered == isStored) return;

            _declutteredSetting.Value = tracked.Decluttered
                                            ? declutteredCornerIcons.Concat(new[] { name }).ToArray()
                                            : declutteredCornerIcons.Where(storedName => !string.Equals(storedName, name, StringComparison.OrdinalIgnoreCase))
                                                                    .ToArray();
        }

        private int GetListSortPriority(TrackedCornerIcon tracked)
        {
            if (tracked.OrderPriority.HasValue) return tracked.OrderPriority.Value;
            if (tracked.OriginalPriority.HasValue) return tracked.OriginalPriority.Value;
            return tracked.Icon.Priority;
        }

        #endregion

        private void InvalidateDisplayedIconsLocked()
        {
            _displayedIcons = null;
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
            public bool StateApplied;
            public bool HiddenByDeclutter;
            public bool NeedsPriorityReapply;
            public bool SuppressPriorityChange;
            public bool Untracked;
            public int? OrderPriority;
            public int? OriginalPriority;
            public int? AppliedPriority;
        }
    }
}
