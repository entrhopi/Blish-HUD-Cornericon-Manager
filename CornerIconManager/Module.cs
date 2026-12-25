using Blish_HUD;
using Blish_HUD.Content;
using Blish_HUD.Controls;
using Blish_HUD.Graphics.UI;
using Blish_HUD.Input;
using Blish_HUD.Modules;
using Blish_HUD.Modules.Managers;
using Blish_HUD.Settings;
using Microsoft.Xna.Framework;
using System;
using System.Collections;
using System.ComponentModel.Composition;
using System.Globalization;
using System.Reflection;
using static Blish_HUD.GameService;

namespace entrhopi.CornerIconManager
{
    [Export(typeof(Blish_HUD.Modules.Module))]
    public class Module : Blish_HUD.Modules.Module
    {
        private const string DeclutteredCornerIconsSetting  = "DeclutteredCornerIcons";
        private const string CornerIconOrderSetting         = "CornerIconOrder";
        private const string CornerIconPositionXSetting     = "CornerIconPositionX";
        private const string CornerIconPositionYSetting     = "CornerIconPositionY";
        private const string CornerIconNativeLayoutSetting  = "CornerIconNativeLayout";
        private const string CornerIconDirectionSetting     = "CornerIconDirection";
        private const string ToggleCornerIconDeclutterSetting = "ToggleCornerIconDeclutter";
        private const int    CornerIconsTabPriority         = int.MaxValue - 20;
        private const int    CornerIconsTabIconAssetId      = 102323;

        private static readonly Logger Logger = Logger.GetLogger<Module>();

        #region Service Managers
        internal SettingsManager SettingsManager => this.ModuleParameters.SettingsManager;
        internal ContentsManager ContentsManager => this.ModuleParameters.ContentsManager;
        #endregion

        private SettingEntry<string[]> _declutteredCornerIcons;
        private SettingEntry<string[]> _cornerIconOrder;
        private SettingEntry<int> _cornerIconPositionX;
        private SettingEntry<int> _cornerIconPositionY;
        private SettingEntry<bool> _cornerIconNativeLayout;
        private SettingEntry<CornerIconDirection> _cornerIconDirection;
        private SettingEntry<KeyBinding> _toggleCornerIconDeclutter;

        private CornerIconController _controller;
        private CornerIconPositioner _positioner;
        private WindowTab _cornerIconsTab;

        [ImportingConstructor]
        public Module([Import("ModuleParameters")] ModuleParameters moduleParameters) : base(moduleParameters) { }

        protected override void DefineSettings(SettingCollection settings)
        {
            // Not shown in the settings panel.
            SettingCollection internalSettings = settings.AddSubCollection("Internal");

            _declutteredCornerIcons = internalSettings.DefineSetting(DeclutteredCornerIconsSetting, Array.Empty<string>());
            _cornerIconOrder        = internalSettings.DefineSetting(CornerIconOrderSetting, Array.Empty<string>());
            _cornerIconPositionX    = internalSettings.DefineSetting(CornerIconPositionXSetting, CornerIconPositioner.FOLLOW_BLISH_DEFAULT);
            _cornerIconPositionY    = internalSettings.DefineSetting(CornerIconPositionYSetting, CornerIconPositioner.FOLLOW_BLISH_DEFAULT);
            _cornerIconNativeLayout = internalSettings.DefineSetting(CornerIconNativeLayoutSetting, true);
            _cornerIconDirection    = internalSettings.DefineSetting(CornerIconDirectionSetting, CornerIconDirection.LeftToRight);

            _toggleCornerIconDeclutter = settings.DefineSetting(
                ToggleCornerIconDeclutterSetting,
                new KeyBinding(),
                () => CornerIconManagerStrings.ToggleDeclutterDisplayName,
                () => CornerIconManagerStrings.ToggleDeclutterDescription);
        }

        protected override void Initialize()
        {
            if (_toggleCornerIconDeclutter != null)
            {
                _toggleCornerIconDeclutter.Value.BlockSequenceFromGw2 = true;
                _toggleCornerIconDeclutter.Value.Enabled              = true;
                _toggleCornerIconDeclutter.Value.Activated            += OnToggleCornerIconDeclutterActivated;
            }

            _controller = new CornerIconController(_declutteredCornerIcons, _cornerIconOrder);
            _controller.Start();

            _positioner = new CornerIconPositioner(
                _controller,
                _cornerIconPositionX,
                _cornerIconPositionY,
                _cornerIconNativeLayout,
                _cornerIconDirection);
            _positioner.Start();
        }

        protected override void OnModuleLoaded(EventArgs e)
        {
            _cornerIconsTab = Overlay.BlishHudWindow.AddTab(
                CornerIconManagerStrings.TabName,
                AsyncTexture2D.FromAssetId(CornerIconsTabIconAssetId),
                () => new CornerIconsView(_controller, _positioner, _toggleCornerIconDeclutter),
                CornerIconsTabPriority);

            Overlay.UserLocaleChanged += OnUserLocaleChanged;

            // Base handler must be called
            base.OnModuleLoaded(e);
        }

        private void OnToggleCornerIconDeclutterActivated(object sender, EventArgs e)
        {
            _controller?.ToggleDeclutterEnabled();
        }

        private void OnUserLocaleChanged(object sender, ValueEventArgs<CultureInfo> e)
        {
            if (_cornerIconsTab != null)
            {
                _cornerIconsTab.Name = CornerIconManagerStrings.TabName;
            }

            _controller?.RequestRefresh();
        }

        protected override void Update(GameTime gameTime)
        {
            _controller?.Update();
            _positioner?.Update();
        }

        public override IView GetSettingsView()
        {
            return new CornerIconManagerSettingsView(this);
        }

        internal void OpenCornerIconsTab()
        {
            GameService.Overlay.QueueMainThreadUpdate(_ => {
                var window = Overlay?.BlishHudWindow;

                if (window == null || _cornerIconsTab == null) return;

                window.Show();

                if (GetNonPublicMemberValue(window, "_tabs") is IList tabs)
                {
                    int index = tabs.IndexOf(_cornerIconsTab);

                    if (index >= 0)
                    {
                        window.SelectedTabIndex = index;
                    }
                }
            });
        }

        /// <inheritdoc />
        protected override void Unload()
        {
            Overlay.UserLocaleChanged -= OnUserLocaleChanged;

            if (_toggleCornerIconDeclutter != null)
            {
                _toggleCornerIconDeclutter.Value.Activated -= OnToggleCornerIconDeclutterActivated;
                _toggleCornerIconDeclutter.Value.Enabled    = false;
            }

            RemoveCornerIconsTab();

            _controller?.Shutdown();
            _positioner?.Shutdown();
            _controller = null;
            _positioner = null;
        }

        private void RemoveCornerIconsTab()
        {
            if (_cornerIconsTab == null) return;

            var window = Overlay?.BlishHudWindow;

            if (window != null)
            {
                // Blish HUD's RemoveTab does not navigate away when the selected tab is removed.
                // Select another tab first so the Corner Icons view is unloaded cleanly.
                if (GetNonPublicMemberValue(window, "_tabs") is IList tabs)
                {
                    var index = tabs.IndexOf(_cornerIconsTab);

                    if (index >= 0 && window.SelectedTabIndex == index && tabs.Count > 1)
                    {
                        window.SelectedTabIndex = index == 0 ? 1 : 0;
                    }
                }

                window.RemoveTab(_cornerIconsTab);
            }

            _cornerIconsTab = null;
        }

        private static object GetNonPublicMemberValue(object instance, string memberName)
        {
            if (instance == null) return null;

            try
            {
                for (var type = instance.GetType(); type != null; type = type.BaseType)
                {
                    var field = type.GetField(memberName, BindingFlags.Instance | BindingFlags.NonPublic);
                    if (field != null)
                    {
                        return field.GetValue(instance);
                    }

                    var property = type.GetProperty(
                        memberName,
                        BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

                    if (property != null)
                    {
                        return property.GetValue(instance);
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.Debug(ex, "Could not read {member} from {type}.", memberName, instance.GetType().FullName);
            }

            return null;
        }
    }
}
