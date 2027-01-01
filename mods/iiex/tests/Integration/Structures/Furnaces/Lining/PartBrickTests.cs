using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures;
using IronIndustryExpanded.Structures.Furnaces;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The brick a furnace part is built of: what pays it, what it draws, and the save that stored
/// none.</summary>
public class PartBrickTests {
  private sealed class StubBlockEntity : BlockEntity;

  private const string Tier1 = "game:refractorybrick-fired-tier1";

  public static TheoryData<string> Twelve =>
    [
      "game:burnedbrick-black",
      "game:burnedbrick-brown",
      "game:burnedbrick-cream",
      "game:burnedbrick-gray",
      "game:burnedbrick-orange",
      "game:burnedbrick-red",
      "game:burnedbrick-tan",
      "game:burnedbrick-clinker",
      "game:burnedbrick-fire",
      "game:refractorybrick-fired-tier1",
      "game:refractorybrick-fired-tier2",
      "game:refractorybrick-fired-tier3",
    ];

  // A part of one paid stage of two bricks, with two of code offered in the hand.
  private static ExRightClickConstructable Offer(string code) {
    var world = new TestWorld();
    var brick = world.RegisterItem(code);
    var block = TestBlocks.Configure(new Block(), "stub:part", 5006);
    block.Textures = new Dictionary<string, CompositeTexture> {
      ["common-burnedbrick-red"] = new(new AssetLocation("game:block/red")),
    };
    var be = new StubBlockEntity {
      Block = block,
      Pos = new BlockPos(0, 0, 0, 0),
    };
    be.Initialize(world.Api);
    var part = new ExRightClickConstructable(be);
    JObject properties = new ConstructionStages()
      .PaidTexture("common", $"{PartBrick.Key}-{{{PartBrick.Key}}}")
      .Stage(_ => { })
      .Stage(s => s.RequireCommon("iiex", 2))
      .Build();
    part.Initialize(world.Api, new JsonObject(properties));
    TestPlayer payer = world.Player();
    payer.Hotbar[0].Itemstack = new ItemStack(brick, 2);
    EnumHandling handling = EnumHandling.PassThrough;
    part.OnBlockInteractStart(
      world.World,
      payer.Player,
      new BlockSelection { Position = new BlockPos(0, 0, 0, 0) },
      ref handling
    );
    return part;
  }

  // Fails when one of PartBrick.Codes is left out, or the stage stores under another key.
  [Theory]
  [MemberData(nameof(Twelve))]
  public void Each_of_the_twelve_bricks_pays_and_is_stored(string code) =>
    Assert.Equal(code, Offer(code).StoredVariant(PartBrick.Key));

  // Fails when RequireCommon's list is widened to game:burnedbrick-*, or takes a brick block or a raw brick.
  [Theory]
  [InlineData("game:burnedbrick-blue")]
  [InlineData("game:claybricks-clinkerrough")]
  [InlineData("game:rawbrick-red")]
  public void Another_brick_does_not_pay(string code) =>
    Assert.Null(Offer(code).StoredVariant(PartBrick.Key));

  // Fails when a texture's name is not the one the paid code's path fills, a face is drawn from another brick, or the
  // unpaid `common` is red1 with no base under it.
  [Fact]
  public void The_definition_lists_a_texture_for_every_brick() {
    var textures = (JObject)
      PartBrick.Textures(ExBlockDef.Create("iiex", "part")).ToJson()[
        "textures"
      ]!;

    Assert.Equal(
      Twelve
        .Cast<object[]>()
        .Select(row => "common-" + ((string)row[0]).Split(':')[1])
        .Append(PartBrick.Key)
        .Order(),
      textures.Properties().Select(p => p.Name).Order()
    );
    Assert.Equal(
      "iiex:block/furnace/refractorybuff1",
      (string)textures["common-refractorybrick-fired-tier1"]!["base"]!
    );
    Assert.Equal(
      "game:block/clay/brick/four/running/red1",
      (string)textures["common-burnedbrick-red"]!["overlays"]![0]!
    );
    Assert.True(
      JToken.DeepEquals(
        textures["common-burnedbrick-red"],
        textures[PartBrick.Key]
      )
    );
  }

  // Fails when Worn answers the block's own source, or a key that does not name the paid texture.
  [Fact]
  public void The_moving_shape_wears_the_paid_brick() {
    ExRightClickConstructable part = Offer("game:burnedbrick-red");
    // The paid faces are read from a synced tree, as a client gets them.
    var synced = new TreeAttribute();
    part.ToTreeAttributes(synced);
    part.FromTreeAttributes(synced, Substitute.For<IWorldAccessor>());
    var own = Substitute.For<ITexPositionSource>();
    var red = new TextureAtlasPosition();
    own["common-burnedbrick-red"].Returns(red);
    var tesselator = Substitute.For<ITesselatorAPI>();
    tesselator.GetTextureSource((Block)null!).ReturnsForAnyArgs(own);

    var worn = PartBrick.Worn(part, tesselator);

    Assert.Equal("common=common-burnedbrick-red", worn.Key);
    Assert.Same(red, worn.Source()["common"]);
  }

  private static TreeAttribute Stored(string key, string value) {
    var wildcards = new TreeAttribute();
    wildcards.SetString(key, value);
    var tree = new TreeAttribute();
    tree["wildcards"] = wildcards;
    return tree;
  }

  private static string? Common(ITreeAttribute tree) =>
    tree.GetTreeAttribute("wildcards")?.GetString(PartBrick.Key);

  // Fails when Rewrite writes nothing, or writes over the brick an earlier load stored.
  [Fact]
  public void An_alpha_cupola_part_reads_as_built_of_tier_1() {
    var world = new TestWorld();
    var parts = AlphaTrees
      .All.Where(s =>
        s.Release == AlphaTrees.Alpha && s.Block.Contains("cupola")
      )
      .ToList();
    Assert.NotEmpty(parts);

    foreach (var saved in parts) {
      TreeAttribute tree = AlphaTrees.Build(saved.Tree, world.World);

      AlphaCommon.Rewrite(tree, "brick1", Tier1);
      Assert.Equal(Tier1, Common(tree));
      AlphaCommon.Rewrite(tree, "brick1", "game:burnedbrick-red");

      Assert.Equal(Tier1, Common(tree));
    }
  }

  // Fails when Rewrite asks the witness alone: a part saving a bands mask of 0 is not an old one.
  [Fact]
  public void A_part_that_saves_a_bands_mask_is_left_without_a_brick() {
    TreeAttribute tree = Stored("brick1", "tier1");
    tree.SetInt("bands", 0);

    AlphaCommon.Rewrite(tree, "brick1", Tier1);

    Assert.Null(Common(tree));
  }

  // Fails when Rewrite stops asking for the witness key.
  [Fact]
  public void A_part_that_stored_no_witness_is_left_without_a_brick() {
    TreeAttribute tree = Stored("wood", "oak");

    AlphaCommon.Rewrite(tree, "brick1", Tier1);

    Assert.Null(Common(tree));
  }
}
