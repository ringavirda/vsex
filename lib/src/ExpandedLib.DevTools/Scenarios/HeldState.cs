using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Scenarios;
using ExpandedLib.Structures;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;

namespace ExpandedLib.DevTools;

/// <summary>Something a case holds outside the world that no checkpoint can write down.</summary>
/// <param name="what">What it is, as the log line names it.</param>
internal sealed class CheckpointRefusal(string what) : Exception(what);

/// <summary>What a case holds outside the world between two top-level steps, as JSON and back.</summary>
internal static class HeldState {
  /// <exception cref="CheckpointRefusal">Something held cannot be written down.</exception>
  public static JObject Write(ScenarioContext ctx) {
    if (ctx.Player?.JoinedHand != null)
      throw new CheckpointRefusal("the joined client that plays the hand");
    var names = new JObject();
    foreach (var (id, placed) in ctx.Setup.AllPlaced)
      names[id] = Placement(ctx, id, placed);
    return new JObject {
      ["names"] = names,
      ["placed"] = Cells(ctx.Placed),
      ["touched"] = Cells(ctx.Touched),
      ["expected"] = Cells(ctx.Expected),
      ["granted"] = new JArray(ctx.Granted),
      ["spawnsSeen"] = new JArray(ctx.SpawnsSeen),
      ["lastBreak"] = ctx.LastBreak is { } broken
        ? new JObject {
          ["declared"] = new JArray(broken.Declared.Select(Stack)),
          ["dropped"] = new JArray(broken.Dropped.Select(Stack)),
        }
        : null,
      ["pack"] = ctx.Pack?.Write(),
      ["player"] = ctx.Player?.Write(),
    };
  }

  /// <summary>Gives <paramref name="ctx"/>, new and over the checkpoint's loaded world, what
  /// <see cref="Write"/> wrote.</summary>
  /// <exception cref="InvalidOperationException">The world or the setup lacks something that was
  /// written.</exception>
  public static void Read(JObject held, ScenarioContext ctx) {
    foreach (var (id, placed) in (JObject)held["names"]!)
      ctx.Setup.Place(id, Placement(ctx, id, (JObject)placed!));
    ctx.Placed.UnionWith(held["placed"]!.Select(Cell));
    ctx.Touched.UnionWith(held["touched"]!.Select(Cell));
    ctx.Expected.UnionWith(held["expected"]!.Select(Cell));
    ctx.Granted.UnionWith(held["granted"]!.Select(g => (string)g!));
    ctx.SpawnsSeen.UnionWith(held["spawnsSeen"]!.Select(s => (long)s));
    if (held["lastBreak"] is JObject broken)
      ctx.LastBreak = new BreakRecord(
        [.. broken["declared"]!.Select(s => Stack(ctx.World, s)!)],
        [.. broken["dropped"]!.Select(s => Stack(ctx.World, s)!)]
      );
    if (held["pack"] is JObject pack)
      (
        ctx.Pack
        ?? throw new InvalidOperationException("the setup has no pack.")
      ).Read(pack);
    if (held["player"] is JObject player)
      ctx.Player!.Read(player, ctx.World, stack => PackLedger.Give(ctx, stack));
  }

  private static JObject Placement(
    ScenarioContext ctx,
    string id,
    SetupPlacement placed
  ) {
    var json = new JObject {
      ["cell"] = Cell(placed.Cell),
      ["cells"] = Cells(placed.Cells),
    };
    if (placed.Frame is not { } frame)
      return json;
    if (frame.Layout != null && ctx.Setup.LayoutAt(frame.Principal) == null)
      throw new CheckpointRefusal(
        $"the layout of \"{id}\", whose structure no longer stands"
      );
    json["frame"] = new JObject {
      ["principal"] = Cell(frame.Principal),
      ["angle"] = frame.Angle,
      ["layout"] = frame.Layout != null,
      ["footprint"] = new JArray(
        frame.Footprint.Select(c => new JObject {
          ["pos"] = Cell(c.Pos),
          ["attach"] = c.AllowAttach,
          ["face"] = c.PortFace,
          ["network"] = c.PortNetworkType,
        })
      ),
    };
    return json;
  }

  private static SetupPlacement Placement(
    ScenarioContext ctx,
    string id,
    JObject json
  ) {
    SetupFrame? frame = null;
    if (json["frame"] is JObject f) {
      BlockPos principal = Cell(f["principal"]!);
      System.Func<Vec3i, BlockPos>? layout = null;
      if ((bool)f["layout"]!)
        layout =
          ctx.Setup.LayoutAt(principal)
          ?? throw new InvalidOperationException(
            $"\"{id}\" came back from the saved world without its structure."
          );
      frame = new SetupFrame(
        principal,
        (int)f["angle"]!,
        [
          .. f["footprint"]!.Select(c => new FillerCell(
            Cell(c["pos"]!),
            (bool)c["attach"]!,
            null,
            null,
            (string?)c["face"],
            (string?)c["network"]
          )),
        ],
        layout
      );
    }
    return new SetupPlacement(
      Cell(json["cell"]!),
      [.. json["cells"]!.Select(Cell)],
      frame
    );
  }

  internal static JArray Cell(BlockPos cell) => new(cell.X, cell.Y, cell.Z);

  internal static BlockPos Cell(JToken cell) =>
    new((int)cell[0]!, (int)cell[1]!, (int)cell[2]!);

  private static JArray Cells(IEnumerable<BlockPos> cells) =>
    new(cells.Select(Cell));

  /// <summary>A stack by its code, size and attributes; a JSON null for null.</summary>
  internal static JToken Stack(ItemStack? stack) =>
    stack == null
      ? JValue.CreateNull()
      : new JObject {
        ["class"] = stack.Class.ToString(),
        ["code"] = stack.Collectible.Code.ToString(),
        ["size"] = stack.StackSize,
        ["attributes"] = Tree(stack.Attributes),
      };

  /// <exception cref="InvalidOperationException">No loaded mod has the stack's code.</exception>
  internal static ItemStack? Stack(IWorldAccessor world, JToken json) {
    if (json is not JObject stack)
      return null;
    var code = new AssetLocation((string)stack["code"]!);
    CollectibleObject held =
      (
        (string?)stack["class"] == nameof(EnumItemClass.Block)
          ? (CollectibleObject?)world.GetBlock(code)
          : world.GetItem(code)
      )
      ?? throw new InvalidOperationException(
        $"no loaded mod has {code}, which the checkpoint holds."
      );
    return new ItemStack(held, (int)stack["size"]!) {
      Attributes = Tree((string)stack["attributes"]!),
    };
  }

  internal static string Tree(ITreeAttribute tree) =>
    Convert.ToBase64String(((TreeAttribute)tree).ToBytes());

  internal static TreeAttribute Tree(string bytes) =>
    TreeAttribute.CreateFromBytes(Convert.FromBase64String(bytes));
}
