// Deliberately broken source for the ModCheck demo; not a playable mod.
using Microsoft.Xna.Framework.Graphics;
using Terraria.ModLoader;

public class ExampleCharm : ModItem
{
    public override void SetStaticDefaults()
    {
        DisplayName.SetDefault("Example Charm");
        _ = ModContent.Request<Texture2D>("DemoMod/Content/MissingGlow");
    }
}
