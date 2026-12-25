using Blish_HUD;
using Gw2Sharp.WebApi;
using System.Globalization;
using System.Resources;

namespace entrhopi.CornerIconManager
{
    internal static class CornerIconManagerStrings
    {
        private static readonly ResourceManager Resources =
            new ResourceManager("entrhopi.CornerIconManager.Strings.Common", typeof(CornerIconManagerStrings).Assembly);

        private static CultureInfo ResourceCulture
        {
            get
            {
                Locale locale = GameService.Overlay?.UserLocale?.Value ?? Locale.English;

                switch (locale)
                {
                    case Locale.German: return CultureInfo.GetCultureInfo("de");
                    case Locale.French: return CultureInfo.GetCultureInfo("fr");
                    case Locale.Spanish: return CultureInfo.GetCultureInfo("es");
                    default: return CultureInfo.InvariantCulture;
                }
            }
        }

        private static string Get(string name)
        {
            return Resources.GetString(name, ResourceCulture) ?? name;
        }

        public static string TabName => Get(nameof(TabName));
        public static string Hint => Get(nameof(Hint));
        public static string Unnamed => Get(nameof(Unnamed));
        public static string ExemptTooltip => Get(nameof(ExemptTooltip));
        public static string ResetButton => Get(nameof(ResetButton));
        public static string ResetButtonTooltip => Get(nameof(ResetButtonTooltip));
        public static string ToggleDeclutterDisplayName => Get(nameof(ToggleDeclutterDisplayName));
        public static string ToggleDeclutterDescription => Get(nameof(ToggleDeclutterDescription));

        public static string PositioningTitle => Get(nameof(PositioningTitle));
        public static string PositionInfoResolution => Get(nameof(PositionInfoResolution));
        public static string PositionInfoIcons => Get(nameof(PositionInfoIcons));
        public static string PositionInfoRange => Get(nameof(PositionInfoRange));
        public static string ResetPositionButton => Get(nameof(ResetPositionButton));
        public static string ResetPositionButtonTooltip => Get(nameof(ResetPositionButtonTooltip));

        public static string OpenCornerIconsTabButton => Get(nameof(OpenCornerIconsTabButton));
        public static string OpenCornerIconsTabButtonTooltip => Get(nameof(OpenCornerIconsTabButtonTooltip));
        public static string SettingsHint => Get(nameof(SettingsHint));

        public static string MoveUpTooltip => Get(nameof(MoveUpTooltip));
        public static string MoveDownTooltip => Get(nameof(MoveDownTooltip));
        public static string MoveLeftTooltip => Get(nameof(MoveLeftTooltip));
        public static string MoveRightTooltip => Get(nameof(MoveRightTooltip));

        public static string NexusShimHint => Get(nameof(NexusShimHint));
        public static string NativeLayoutLabel => Get(nameof(NativeLayoutLabel));
        public static string NativeLayoutTooltip => Get(nameof(NativeLayoutTooltip));

        public static string DirectionLabel => Get(nameof(DirectionLabel));
        public static string DirectionTooltip => Get(nameof(DirectionTooltip));
        public static string DirectionLeftToRight => Get(nameof(DirectionLeftToRight));
        public static string DirectionRightToLeft => Get(nameof(DirectionRightToLeft));
        public static string DirectionTopToBottom => Get(nameof(DirectionTopToBottom));
        public static string DirectionBottomToTop => Get(nameof(DirectionBottomToTop));
    }
}
