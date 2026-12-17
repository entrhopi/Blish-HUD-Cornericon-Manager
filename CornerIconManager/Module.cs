using Blish_HUD;
using Blish_HUD.Content;
using Blish_HUD.Controls;
using Blish_HUD.Modules;
using Blish_HUD.Settings;
using Microsoft.Xna.Framework;
using System;
using System.Collections;
using System.ComponentModel.Composition;
using System.Reflection;
using static Blish_HUD.GameService;

namespace entrhopi.CornerIconManager
{
    [Export(typeof(Blish_HUD.Modules.Module))]
    public class Module : Blish_HUD.Modules.Module
    {
        private const string DeclutteredCornerIconsSetting = "DeclutteredCornerIcons";
        private const int CornerIconsTabPriority = int.MaxValue - 20;
        private const int CornerIconsTabIconAssetId = 102323;

        private static readonly Logger Logger = Logger.GetLogger<Module>();

        private SettingEntry<string[]> _declutteredCornerIcons;

        private CornerIconController _controller;
        private WindowTab _cornerIconsTab;

        [ImportingConstructor]
        public Module([Import("ModuleParameters")] ModuleParameters moduleParameters) : base(moduleParameters) { }

        protected override void DefineSettings(SettingCollection settings)
        {
            // Not shown in the settings panel.
            SettingCollection internalSettings = settings.AddSubCollection("Internal");

            _declutteredCornerIcons = internalSettings.DefineSetting(DeclutteredCornerIconsSetting, Array.Empty<string>());
        }

        protected override void Initialize()
        {
            _controller = new CornerIconController(_declutteredCornerIcons);
            _controller.Start();
        }

        protected override void OnModuleLoaded(EventArgs e)
        {
            _cornerIconsTab = Overlay.BlishHudWindow.AddTab(
                "Corner Icons",
                AsyncTexture2D.FromAssetId(CornerIconsTabIconAssetId),
                () => new CornerIconsView(_controller),
                CornerIconsTabPriority);

            // Base handler must be called
            base.OnModuleLoaded(e);
        }

        protected override void Update(GameTime gameTime)
        {
            _controller?.Update();
        }

        /// <inheritdoc />
        protected override void Unload()
        {
            RemoveCornerIconsTab();

            _controller?.Shutdown();
            _controller = null;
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
