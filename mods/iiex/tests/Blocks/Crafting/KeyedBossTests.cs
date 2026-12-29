using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Testing;
using IronIndustryExpanded.Networks.Energy.Shafts.Takeoff;
using IronIndustryExpanded.Networks.Energy.Wheels.BreastWheel;
using IronIndustryExpanded.Networks.Energy.Wheels.Flywheels;
using IronIndustryExpanded.Structures.Crafting.Workbench;
using IronIndustryExpanded.Structures.Machines.BellyHelve;
using IronIndustryExpanded.Structures.Machines.FastenerBenches;
using IronIndustryExpanded.Structures.Machines.Lathe;
using IronIndustryExpanded.Structures.Machines.RollingMill;
using IronIndustryExpanded.Structures.Machines.Shear;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The cast bosses keyed at the vice, the bills that pay them worked, and the rim pinion paid cut.</summary>
[Collection(ItemViewsCollection.Name)]
public class KeyedBossTests(WorkbenchSequenceTests.BenchWorld shared)
  : IClassFixture<WorkbenchSequenceTests.BenchWorld> {
  private readonly WorkbenchViceTests vice = new(shared);

  private static readonly (
    string Cast,
    string Item,
    int Chisel,
    int File
  )[] Keyed =
  [
    ("iiex:casthandwheel", "iiex:handwheel", 2, 1),
    ("iiex:cast-flywheel-boss", "iiex:flywheel-boss", 5, 2),
    ("iiex:cast-flywheellarge-boss", "iiex:flywheellarge-boss", 8, 3),
  ];

  public static TheoryData<string, string, int, int> KeyedRows() {
    var rows = new TheoryData<string, string, int, int>();
    foreach (var (cast, item, chisel, file) in Keyed)
      rows.Add(cast, item, chisel, file);
    return rows;
  }

  // Fails when a cast boss, its route worked to the hits it holds, gives no worked item or no bit, or the item
  // comes without the calipers' step.
  [Theory]
  [MemberData(nameof(KeyedRows))]
  public void Keyed_bosses_work_to_their_items_at_the_vice(
    string cast,
    string item,
    int chisel,
    int file
  ) {
    string? pick =
      cast == "iiex:cast-flywheellarge-boss"
        ? "iiex:large flywheel boss (on the top)"
        : null;
    List<string> cut = vice.Cut(
      cast,
      p => {
        vice.Swing(p, "game:chisel-iron", "game:hammer-copper", chisel);
        vice.Swing(p, "iiex:file-iron", null, file);
        vice.Work(p, "iiex:calipers-iron", null, 1.2f);
      },
      pick
    );
    List<string> ungauged = vice.Cut(
      cast,
      p => {
        vice.Swing(p, "game:chisel-iron", "game:hammer-copper", chisel);
        vice.Swing(p, "iiex:file-iron", null, file);
      },
      pick
    );

    Assert.Contains(item, cut);
    Assert.Single(cut, "iiex:metalbit-castiron");
    Assert.DoesNotContain(item, ungauged);
  }

  private const string Boss = "iiex:cast-flywheellarge-boss";

  private const string EyeRoute = "iiex:large flywheel boss eye (on the top)";

  // Fails when the top lays a blank several routes take without a pick, so the first route is worked silently, or a
  // pick for a top blank is refused.
  [Fact]
  public void A_top_blank_with_two_routes_is_laid_by_its_pick_only() {
    WorkbenchViceTests.Placed p = vice.Bench(new BlockPos(20, 1, 2));
    p.Player.Hold(vice.Stack(Boss));

    Assert.True(vice.ClickVice(p));
    Assert.False(p.Bench.Lay(p.Player.Player));
    Assert.False(p.Bench.TopLaid);
    Assert.False(p.Player.ActiveSlot.Empty);

    Assert.True(p.Bench.SeatPicked(p.Player.Player, EyeRoute));
    Assert.True(p.Bench.TopLaid);
    Assert.True(p.Bench.SeatedRoute()!.Job.Answers(EyeRoute));
  }

  // Fails when a click on the top with a blank several routes take opens no picker on the client, or the part clicked
  // in it lays the blank on another route.
  [Fact]
  public void A_click_on_the_top_opens_the_picker_and_the_part_clicked_lays_the_boss() {
    WorkbenchViceTests.Placed server = vice.Bench(new BlockPos(36, 1, 2));
    server.Player.Hold(vice.Stack(Boss));
    using WindowRig rig = WindowTestRig.Open(
      shared.World.World,
      1f,
      "en",
      (id, data) =>
        server.Bench.OnReceivedClientPacket(server.Player.Player, id, data)
    );
    IWorldAccessor seen = rig.Api.World;
    ((ICoreAPI)rig.Api).World.Returns(seen);
    rig.Api.Gui.LoadedGuis.Returns([]);
    WorkbenchViceTests.Placed client = vice.Bench(new BlockPos(44, 1, 2));
    client.Player.Hold(vice.Stack(Boss));
    ICoreAPI own = client.Bench.Api;
    client.Bench.Api = rig.Api;
    try {
      Assert.True(vice.ClickVice(client));
      object picker = ReflectionHelpers.GetField(client.Bench, "_picker")!;
      int eye = ViceRoutes
        .Offered(shared.World.World, vice.Stack(Boss))
        .Select(ViceRouteNames.Of)
        .ToList()
        .IndexOf(EyeRoute);
      picker
        .GetType()
        .GetMethod(
          "OnSlotClick",
          BindingFlags.Instance | BindingFlags.NonPublic
        )!
        .Invoke(picker, [eye]);
    } finally {
      client.Bench.Api = own;
    }

    Assert.True(server.Bench.TopLaid);
    Assert.True(server.Bench.SeatedRoute()!.Job.Answers(EyeRoute));
  }

  // Fails when a pick of the eye's route is dropped on the top, or a boss taken off with its eye drilled and laid
  // again goes on by the keyway's route.
  [Fact]
  public void A_boss_picked_for_its_eye_is_bored_and_keeps_the_pick_when_laid_again() {
    WorkbenchViceTests.Placed p = vice.Bench(new BlockPos(28, 1, 2));
    vice.Seat(p, vice.Stack(Boss), EyeRoute);
    vice.Work(p, "iiex:handdrill-iron", null, 6.2f);
    Assert.True(vice.ClickVice(p));
    ItemStack half = p
      .Player.Hotbar.Append(p.Player.ActiveSlot)
      .First(s => !s.Empty && s.Itemstack.Collectible.Code.ToString() == Boss)
      .Itemstack.Clone();
    foreach (ItemSlot slot in p.Player.Hotbar)
      slot.Itemstack = null;

    vice.Seat(p, half);
    Assert.True(p.Bench.SeatedRoute()!.Job.Answers(EyeRoute));
    vice.Swing(p, "iiex:file-iron", null, 4);

    Assert.Equal(
      "iiex:bored-flywheellarge-boss",
      p.Bench.Inventory[BlockEntityWorkbench.ViceSlot]
        .Itemstack.Collectible.Code.ToString()
    );
  }

  private static IEnumerable<string> Bills(ExBlockDef def) =>
    (
      (JArray)
        def.ToJson()["entityBehaviors"]!.Single(b =>
          (string?)b["name"] == "ExRightClickConstructable"
        )["properties"]!["stages"]!
    )
      .SelectMany(s => (JArray?)s["requireStacks"] ?? [])
      .Select(r => (string)r["code"]!);

  // Fails when a breast wheel's stages or either flywheel's axle stage pay a cast boss in place of the worked
  // item, or drop one: both wheels, each drawn and mirrored, pay the handwheel and no cast coupling box.
  [Fact]
  public void Keyed_bosses_are_paid_worked() {
    string[] castBreast = ["iiex:casthandwheel", "iiex:castcouplingbox"];
    ExBlockDef[] breastWheels = [.. BlockBreastWheel.Definitions("iiex")];
    Assert.Equal(4, breastWheels.Length);
    foreach (ExBlockDef def in breastWheels) {
      string[] bill = [.. Bills(def)];
      Assert.Contains("iiex:handwheel", bill);
      Assert.All(castBreast, code => Assert.DoesNotContain(code, bill));
    }

    string[] flywheel = [.. Bills(BlockFlywheel.Definitions("iiex").Single())];
    Assert.Contains("iiex:flywheel-boss", flywheel);
    Assert.DoesNotContain("iiex:cast-flywheel-boss", flywheel);
    string[] large =
    [
      .. Bills(BlockFlywheelLarge.Definitions("iiex").Single()),
    ];
    Assert.Contains("iiex:flywheellarge-boss", large);
    Assert.DoesNotContain("iiex:cast-flywheellarge-boss", large);
  }

  // Fails when the lathe, the take-off or the large breast wheel draws a port end as an overlap coupling box, its
  // shoulder or key, or the take-off draws a third sole plate under its two standards.
  [Theory]
  [InlineData("forming/lathe.json")]
  [InlineData("mpenergy/takeoff.json")]
  [InlineData("mpenergy/breastwheellarge.json")]
  public void Port_ends_draw_no_overlap_coupling_box(string shape) {
    var drawn = new List<string>();
    void Walk(JToken elements) {
      foreach (JToken e in elements) {
        drawn.Add((string)e["name"]!);
        if (e["children"] is JArray children)
          Walk(children);
      }
    }
    Walk(
      JObject.Parse(
        File.ReadAllText(
          Path.Combine(RepoPaths.Assets("iiex"), "shapes", shape)
        )
      )["elements"]!
    );

    Assert.DoesNotContain(
      drawn,
      name => Regex.IsMatch(name, @"^Coupling[NSE](Box\d*|Shoulder\d*|Key)$")
    );
    if (shape.EndsWith("takeoff.json"))
      Assert.Equal(
        ["SolePlate1", "SolePlate2"],
        drawn.Where(n => n.StartsWith("SolePlate"))
      );
  }

  // Fails when a machine's drive-face stage pays a coupling box, cast or worked, or the take-off's socket stage
  // stops paying the cast box.
  [Fact]
  public void Drive_faces_pay_no_coupling_box() {
    ExBlockDef[] machines =
    [
      .. BlockBellyHelve.Definitions("iiex"),
      .. BlockShear.Definitions("iiex"),
      .. BlockRollingMill.Definitions("iiex"),
      .. BlockFastenerBench.Definitions("iiex"),
      .. BlockLathe.Definitions("iiex"),
    ];
    Assert.NotEmpty(machines);
    string[][] bills = [.. machines.Select(def => Bills(def).ToArray())];
    Assert.All(
      bills,
      bill => Assert.DoesNotContain("iiex:castcouplingbox", bill)
    );
    Assert.Contains(
      "iiex:castcouplingbox",
      BlockTakeoff.Definitions("iiex").SelectMany(Bills)
    );
  }

  // Fails when a breast wheel's rim gearing stage pays the uncut large gear blank, or other than one spur gear.
  [Fact]
  public void Rim_pinion_is_the_cut_spur_gear() {
    foreach (ExBlockDef def in BlockBreastWheel.Definitions("iiex")) {
      string[] bill = [.. Bills(def)];
      Assert.Single(bill, "iiex:spurgear");
      Assert.DoesNotContain("iiex:castgearblankspur", bill);
    }
  }
}
