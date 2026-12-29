using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Util;

namespace ExpandedLib.Catalogues;

/// <summary>A place on a machine that holds a piece.</summary>
/// <param name="Origin">Where the centre of a piece that declares no pose stands, voxels of the machine's frame facing
/// north; null when each job poses its own.</param>
/// <param name="Rotation">That piece's turn about X, then Y, then Z, degrees; null for none.</param>
/// <param name="Clamp">Name of the part that closes on the piece; null for none.</param>
/// <param name="Boxes">Selection boxes of the empty seat, voxels of the machine's frame; null for none.</param>
/// <param name="Parent">Element of the machine's shape the seat rides on; null for none.</param>
/// <param name="Scale">Size of the seated piece against its own shape, above 0.</param>
/// <param name="Centres">Whether the piece hangs between headstock and tailstock.</param>
/// <param name="Hides">Elements of the machine's shape not drawn while the seat holds a piece; null for none. iiex's
/// lathe, shaper and drilling press leave them out; <c>BlockEntityMachineTool</c> itself leaves none out.</param>
/// <param name="EvenAlong">The axis of the piece's own shape along which every piece held here is even about the middle
/// of its cell; the mirrored hand of a two-handed machine turns the piece by it.</param>
public sealed record JobSeat(
  float[]? Origin = null,
  float[]? Rotation = null,
  string? Clamp = null,
  float[][]? Boxes = null,
  string? Parent = null,
  float Scale = 1f,
  bool Centres = false,
  string[]? Hides = null,
  EnumAxis EvenAlong = EnumAxis.Z
);

/// <summary>
/// What a machine offers other mods: the key its jobs name, its words, the blocks that are the machine, its seats and
/// the schema its jobs' <see cref="Job.Work"/> blocks follow. Declared by one file in <c>config/jobmachines/</c>.
/// </summary>
/// <param name="Key">The domain-qualified key jobs name in <see cref="Job.Machine"/>, such as
/// <c>iiex:workbench-vice</c>.</param>
/// <param name="Name">Lang key of the machine's name as a process line says it, with its domain.</param>
/// <param name="Action">Lang key of the line that tells a player to work a piece there, with its domain; argument 0 is
/// the number of steps.</param>
/// <param name="Blocks">Codes of the blocks that work its jobs, wildcards allowed, one or more; a bill draws the first.</param>
/// <param name="Work">Id of the <see cref="IJobWorkSchema"/> its jobs' work blocks follow.</param>
/// <param name="Department">The bill's department the machine's work is listed under.</param>
/// <param name="Seats">The seats a job's <see cref="JobShow.Seat"/> may name, by name; empty for none.</param>
/// <param name="Parts">Names of the parts a clip of another mod may move; empty for none.</param>
/// <param name="Data">Values for the work schema, checked by <see cref="IJobWorkSchema.CheckMachine"/>; or null.</param>
/// <param name="Line">Lang key of a job's process sentence, given the input's and output's names; null for "crafted".</param>
public sealed record JobMachine(
  string Key,
  string Name,
  string Action,
  string[] Blocks,
  string Work,
  string Department,
  IReadOnlyDictionary<string, JobSeat> Seats,
  string[] Parts,
  JsonObject? Data = null,
  string? Line = null
) {
  /// <summary>Whether <paramref name="block"/> is one of the machine's blocks.</summary>
  public bool IsWorkedBy(CollectibleObject? block) =>
    block?.Code != null
    && Blocks.Any(b => WildcardUtil.Match(new AssetLocation(b), block.Code));
}
