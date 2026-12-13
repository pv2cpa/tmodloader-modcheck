using Terraria;
using Terraria.ID;
using Terraria.ModLoader;

namespace LanternTrail.Content.Items;

public sealed class LanternCharm : ModItem
{
    // Reference vanilla art; do not copy the PNG into the project.
    public override string Texture => $"Terraria/Images/Item_{ItemID.Torch}";

    public override void SetDefaults()
    {
        Item.width = 18;
        Item.height = 18;
        Item.accessory = true;
        Item.rare = ItemRarityID.Blue;
    }

    public override void UpdateAccessory(Player player, bool hideVisual)
    {
        // This effect is visual only: no world, inventory or save mutation.
        if (!Main.dedServ && !hideVisual)
            Lighting.AddLight(player.Center, 0.55f, 0.35f, 0.12f);
    }

    public override void AddRecipes()
    {
        CreateRecipe()
            .AddIngredient(ItemID.Torch, 3)
            .AddIngredient(ItemID.FallenStar)
            .AddTile(TileID.WorkBenches)
            .Register();
    }
}
