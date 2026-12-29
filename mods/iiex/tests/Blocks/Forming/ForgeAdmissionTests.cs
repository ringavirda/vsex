using System.IO;
using System.Linq;
using System.Reflection;
using ExpandedLib.Industry.Forming;
using ExpandedLib.Industry.Metals;
using ExpandedLib.Testing;
using HarmonyLib;
using IronIndustryExpanded.BlockStructures.Forming;
using IronIndustryExpanded.BlockStructures.Forming.Items;
using IronIndustryExpanded.Patches;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The prefix on the vanilla forge's <c>OnPlayerInteract</c>: which held stock it refuses and when.</summary>
[Collection(HarmonyCollection.Name)]
public class ForgeAdmissionTests {
  private static ItemStack Stock(
    string form,
    float? thickness = null,
    string? family = null
  ) {
    var item = new ItemStockPiece {
      Code = new AssetLocation("iiex:stock-" + form),
      ItemId = 1,
      Attributes = new JsonObject(
        JToken.Parse($$"""{ "stockForm": "{{form}}" }""")
      ),
    };
    var stack = new ItemStack(item);
    if (thickness is { } t)
      new WorkPiece(StockFormRegistry.Shared.All[form], t, 0f, family).ToStack(
        stack
      );
    return stack;
  }

  // Fails when the unknown-form refusal is removed: cast stock of a form nothing registers is taken.
  [Fact]
  public void Stock_of_an_unknown_form_is_refused() {
    ItemStack cast = Stock("bloom");
    cast.Attributes.SetString("stockForm", "castbillet");

    Assert.Equal(
      ForgeAdmissionPatch.TooLongError,
      ForgeAdmissionPatch.Refusal(cast)
    );
  }

  // Fails when the refusal is made for every item, not stock alone.
  [Fact]
  public void An_item_that_is_not_stock_is_left_to_vanilla() {
    var item = new Item {
      Code = new AssetLocation("game:ingot-iron"),
      ItemId = 2,
    };

    Assert.Null(ForgeAdmissionPatch.Refusal(new ItemStack(item)));
    Assert.Null(ForgeAdmissionPatch.Refusal(null));
  }

  // Fails when the size check is dropped from the refusal.
  [Fact]
  public void Forge_takes_the_bloom() =>
    Assert.Null(ForgeAdmissionPatch.Refusal(Stock("bloom")));

  [Fact]
  public void Forge_takes_merchant_bar_at_1_0() =>
    Assert.Null(ForgeAdmissionPatch.Refusal(Stock("merchantbar", 1f)));

  [Fact]
  public void Forge_refuses_merchant_bar_at_0_75() =>
    Assert.Equal(
      ForgeAdmissionPatch.TooLongError,
      ForgeAdmissionPatch.Refusal(Stock("merchantbar", 0.75f))
    );

  [Fact]
  public void Forge_refuses_plate_bar() =>
    Assert.Equal(
      ForgeAdmissionPatch.TooLongError,
      ForgeAdmissionPatch.Refusal(Stock("platebar", 0.25f))
    );

  // Fails when the sneak test is dropped: a plain click taking the piece out of the forge is refused too.
  [Fact]
  public void A_plain_click_is_left_to_vanilla() =>
    Assert.Null(
      ForgeAdmissionPatch.Judge(false, false, Stock("platebar", 0.25f))
    );

  // Fails when the occupied test is dropped: a click merging onto a forge already holding work is refused.
  [Fact]
  public void A_forge_holding_work_is_left_to_vanilla() =>
    Assert.Null(
      ForgeAdmissionPatch.Judge(true, true, Stock("platebar", 0.25f))
    );

  [Fact]
  public void A_sneaking_click_on_an_empty_forge_is_judged() =>
    Assert.Equal(
      ForgeAdmissionPatch.TooLongError,
      ForgeAdmissionPatch.Judge(true, false, Stock("platebar", 0.25f))
    );

  // Fails when the client's line is dropped: the refused click sends no packet, so nothing is said at all.
  [Fact]
  public void A_refused_click_says_its_line_on_the_client() {
    var capi = Substitute.For<ICoreClientAPI>();
    var forge = new BlockEntityForge { Api = capi };
    var player = Substitute.For<IPlayer>();
    var entity = new EntityPlayer();
    entity.Controls.ShiftKey = true;
    player.Entity.Returns(entity);
    var held = new DummySlot(Stock("platebar", 0.25f));
    player.InventoryManager.ActiveHotbarSlot.Returns(held);
    object?[] args = [forge, player, true, null, false, 0f];

    bool vanilla = (bool)
      typeof(ForgeAdmissionPatch)
        .GetMethod(nameof(ForgeAdmissionPatch.Prefix))!
        .Invoke(null, args)!;

    Assert.False(vanilla);
    Assert.False((bool)args[2]!);
    capi.Received(1)
      .TriggerIngameError(
        forge,
        ForgeAdmissionPatch.TooLongError,
        Lang.Get("ingameerror-" + ForgeAdmissionPatch.TooLongError)
      );
  }

  // Fails when the prefix's target or signature moves off vanilla's `OnPlayerInteract`.
  [Fact]
  public void The_prefix_patches_the_forge() {
    MethodBase original = typeof(BlockEntityForge).GetMethod(
      nameof(BlockEntityForge.OnPlayerInteract)
    )!;
    var harmony = new Harmony("iiextest.forgeadmission");
    try {
      harmony.CreateClassProcessor(typeof(ForgeAdmissionPatch)).Patch();

      Assert.Contains(
        Harmony.GetPatchInfo(original).Prefixes,
        p => p.owner == "iiextest.forgeadmission"
      );
    } finally {
      harmony.UnpatchAll("iiextest.forgeadmission");
    }
  }
}

/// <summary>The forge's refusal of family ingots that cannot be smithed, through the shipped metal descriptors.</summary>
[Collection("MetalRegistry")] // the registry is a process-wide static; serialize the mutating classes
public class ForgeAdmissionIngotTests {
  public ForgeAdmissionIngotTests() {
    MetalRegistry.Clear();
    foreach (string metal in new[] { "castiron", "pigiron", "cruciblesteel" }) {
      MetalDef? def = JsonConvert.DeserializeObject<MetalDef>(
        File.ReadAllText(
          Path.Combine(
            RepoPaths.Assets("iiex"),
            "config",
            "metals",
            $"{metal}.json"
          )
        )
      );
      Assert.NotNull(def);
      MetalRegistry.Register(def!);
    }
    MetalRegistry.Register(
      new MetalDef { Code = "iron", MoltenItem = "game:ingot-iron" }
    );
  }

  private static ItemStack Ingot(string code) =>
    new(new Item { Code = new AssetLocation(code), ItemId = 3 });

  // Fails when the anvil-tier test is flipped or dropped: cast iron is taken, or crucible steel is refused.
  [Theory]
  [InlineData("iiex:ingot-castiron")]
  [InlineData("iiex:ingot-pigiron")]
  public void A_family_ingot_without_an_anvil_tier_is_refused(string code) =>
    Assert.Equal(
      ForgeAdmissionPatch.NotSmithableError,
      ForgeAdmissionPatch.Refusal(Ingot(code))
    );

  [Fact]
  public void A_family_ingot_with_an_anvil_tier_is_admitted() =>
    Assert.Null(ForgeAdmissionPatch.Refusal(Ingot("iiex:ingot-cruciblesteel")));

  // Fails when the family test is dropped: vanilla iron, registered as a baseline metal with no tier, is refused.
  [Fact]
  public void A_vanilla_ingot_is_admitted() =>
    Assert.Null(ForgeAdmissionPatch.Refusal(Ingot("game:ingot-iron")));

  // Fails when the sneak test is dropped from the judgement of a family ingot.
  [Fact]
  public void A_plain_click_with_cast_iron_is_left_to_vanilla() =>
    Assert.Null(
      ForgeAdmissionPatch.Judge(false, false, Ingot("iiex:ingot-castiron"))
    );
}

/// <summary>The forge takes stock only through <c>forgable</c>: every stock piece sets it, and of vanilla's rods the
/// iron one alone.</summary>
[Collection(SharedIiex.Name)]
public class ForgeAdmissionFlagTests(SharedIiex shared) {
  private readonly TestWorld _world = shared.World;

  // Fails when the patch sets forgable or inForgeTransform on every rod, or leaves either off the iron rod.
  [Fact]
  public void Only_iron_rod_forgable() {
    var rods = _world
      .World.Items.Where(i =>
        i.Code?.Path.StartsWith("rod-") == true && i.Code.Domain == "game"
      )
      .ToList();

    Assert.Contains(rods, r => r.Code.Path == "rod-iron");
    foreach (Item rod in rods) {
      bool forgable = rod.Attributes?.IsTrue("forgable") == true;
      Assert.Equal(rod.Code.Path == "rod-iron", forgable);
      Assert.Equal(
        forgable,
        rod.Attributes?["inForgeTransform"].Exists == true
      );
    }
  }

  // Fails when a stock item loses either attribute, or the cast stock's variants are left out.
  [Fact]
  public void Every_stock_piece_is_forgable() {
    var stock = _world.World.Items.Where(i => i is ItemStockPiece).ToList();

    Assert.Contains(stock, s => s.Code.Path == "stock-bloom");
    Assert.Contains(stock, s => s.Code.Path.StartsWith("caststock-"));
    foreach (Item piece in stock) {
      Assert.True(piece.Attributes?.IsTrue("forgable"), piece.Code.ToString());
      Assert.True(
        piece.Attributes?["inForgeTransform"].Exists,
        piece.Code.ToString()
      );
    }
  }

  private static ItemStack Rolled(string code) =>
    new(new Item { Code = new AssetLocation("iiex:" + code), ItemId = 3 });

  // Fails when the size check skips rolled feedstock: a merchant bar, 20 long, would be taken.
  [Fact]
  public void Forge_refuses_rolled_merchantbar() =>
    Assert.Equal(
      ForgeAdmissionPatch.TooLongError,
      ForgeAdmissionPatch.Refusal(Rolled("merchantbar"))
    );

  // Fails when the refusal is made for a rolled product that is not feedstock.
  [Fact]
  public void Forge_leaves_a_nailplate_to_vanilla() =>
    Assert.Null(ForgeAdmissionPatch.Refusal(Rolled("nailplate")));
}
