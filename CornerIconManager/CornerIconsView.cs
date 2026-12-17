using Blish_HUD.Controls;
using Blish_HUD.Graphics.UI;
using Microsoft.Xna.Framework;

namespace entrhopi.CornerIconManager
{
    /// <summary>
    /// View used to list the loaded <see cref="CornerIcon"/>s so that they can be rearranged
    /// and decluttered.
    /// </summary>
    internal sealed class CornerIconsView : View
    {
        private const int ROW_PADDING = 12;

        protected override void Build(Container buildPanel)
        {
            var cornerIconsPanel = new Panel
            {
                ShowBorder = true,
                Width      = buildPanel.Width,
                Height     = buildPanel.Height,
                Title      = "Corner Icons",
                CanScroll  = true,
                Parent     = buildPanel
            };

            int contentWidth = cornerIconsPanel.ContentRegion.Width - (ROW_PADDING * 2);

            new Label
            {
                Text      = "Check an icon to declutter it. Use the arrows to move it.",
                Width     = contentWidth,
                Height    = 28,
                TextColor = Color.LightGray,
                Parent    = cornerIconsPanel
            };
        }
    }
}
