using System;
using System.Collections.Generic;
using System.Numerics;
using ExpandedLib.Rendering;
using Vintagestory.API.Client;
using Vintagestory.API.MathTools;

namespace ExpandedLib.Motion;

/// <summary>What a machine hands <see cref="BEBehaviorMotion"/>. Every member may be left out. The functions read
/// synced state and do not mutate: the state and the numbers are asked on the main thread at most once a drawn frame,
/// and on physics threads by the box lookups.</summary>
/// <remarks>The moving parts and what is carried are drawn without blending: a see-through face draws whole, or not at
/// all below a tenth.</remarks>
public sealed class MotionSetup {
  /// <summary>The clips the machine shows and the offsets on them; null, or a null answer, is rest. A function that
  /// answers from storage it fills again needs a block entity that is itself an <see cref="IMotionSource"/> and never
  /// answers null, so that only the main thread asks it.</summary>
  public System.Func<MotionState?>? State { get; init; }

  /// <summary><see cref="State"/> one server tick before; null answers the present one.</summary>
  public System.Func<MotionState?>? PreviousState { get; init; }

  /// <summary>The number behind a <c>value</c> or <c>spin</c> part of the layout, by the name the part's
  /// <c>value</c> key gives, as <see cref="IMotionSource.MotionValue"/>; null leaves the part at rest.</summary>
  public System.Func<string, float?>? Values { get; init; }

  /// <summary>True when the entity tesselates the machine's still body itself: only the moving parts and what is
  /// carried are drawn, no chunk redraw is asked, and the entity leaves the elements the clips key out of its own
  /// mesh.</summary>
  public bool OwnBody { get; init; }

  /// <summary>What rides on the machine now. Asked at each <see cref="BEBehaviorMotion.Refresh"/>.</summary>
  public System.Func<
    IReadOnlyList<MotionAttachment>
  >? Attachments { get; init; }

  /// <summary>The machine's refinement of a construction stage's elements, as <c>selectiveElements</c> reads
  /// them; null draws the stage's own.</summary>
  public System.Func<string[]?, string[]?>? Compose { get; init; }

  /// <summary>Names of elements not drawn now, with their children, case ignored. Asked at each
  /// <see cref="BEBehaviorMotion.Refresh"/>. What an <c>IUndrawnElements</c> block never draws is left out without
  /// being named here.</summary>
  public System.Func<string[]?>? Hidden { get; init; }

  /// <summary>Paths from the shape's root of elements that move by an offset of <see cref="State"/> and that no
  /// clip keys. The layout's value and spin parts are taken without being named here. Such a part is culled by its
  /// rest box widened by its largest side.</summary>
  public IReadOnlyList<string> Sourced { get; init; } = [];

  /// <summary>The textures the machine's shape wears now, such as a fitted cutter's metal or a paid brick; null, or a
  /// null answer, is the block's own. Asked on the main thread at each <see cref="BEBehaviorMotion.Refresh"/> and,
  /// from <see cref="BEBehaviorMotion.WarmStages"/>, again as each stage is built. A mounted piece needs none: an
  /// attachment's mesh names its own.</summary>
  public System.Func<MotionTextures?>? Textures { get; init; }

  /// <summary>The glow of a moving part, by its element's path from the shape's root; null, or a null answer, adds
  /// none. Asked on the main thread each drawn frame for each part, in view or not. The still body takes none: a
  /// still element that is to glow is named in <see cref="Sourced"/>.</summary>
  public System.Func<string, MotionGlow?>? Glow { get; init; }
}

/// <summary>A machine's own texture source in place of its block's, with the name its meshes are shared
/// under.</summary>
/// <param name="Key">Names what <paramref name="Source"/> answers: two machines whose sources answer alike give one
/// key and share their meshes, two that differ never do.</param>
/// <param name="Source">Makes the source, on the main thread, only when the meshes are not held yet. It answers what
/// <paramref name="Key"/> names even when the machine has changed since.</param>
public sealed record MotionTextures(
  string Key,
  System.Func<ITexPositionSource> Source
);

/// <summary>How hot a part looks.</summary>
/// <param name="Level">Vertex glow added to the part's own, 0 to 255; drawn in steps of 17, the nearest.</param>
public readonly record struct MotionGlow(int Level) {
  /// <summary>Red, green and blue, each 0 to 1, more ignored: the light of the part is turned toward it in proportion
  /// to <see cref="Level"/>, so it shows less under a bright sky. Null leaves the light as it is.</summary>
  public float[]? Color { get; init; }

  /// <summary>The temperature, degrees C, of a work piece the part is. While it glows by
  /// <see cref="HeatGlow.Vertex"/> the part is drawn by itself as <see cref="HeatShader.Work"/> draws that piece,
  /// and <see cref="Level"/> and <see cref="Color"/> are not read. Null, or a temperature under the glow, leaves the
  /// part to them. On a <see cref="MotionAttachment.WorkItem"/> it is the piece's temperature, hot or cold.</summary>
  public float? WorkTempC { get; init; }
}

/// <summary>A mesh a machine carries: a tool, a piece on a bed, chips.</summary>
/// <param name="Mesh">The mesh at its place in the principal's cell with the machine at rest, in blocks, facing
/// north, its <c>TextureIds</c> naming the atlas pages it draws from. Carried meshes given as one object are drawn
/// together; never changed after it is handed over.</param>
public sealed record MotionAttachment(MeshData Mesh) {
  /// <summary>Path of the element it rides on, or null to stand with the block.</summary>
  public string? Element { get; init; }

  /// <summary>Where the mesh stands from <see cref="Mesh"/>'s place, before the element's motion, as a row-vector
  /// matrix in voxels; null for where it is. Asked at most once a drawn frame.</summary>
  public System.Func<Matrix4x4>? Place { get; init; }

  /// <summary>The box the mesh stays in through its whole path, in blocks, facing north; null takes the element's
  /// path with <see cref="Place"/> as it answers when the mesh is handed over.</summary>
  public Cuboidf? Reach { get; init; }

  /// <summary>The mesh's glow, asked as <see cref="MotionSetup.Glow"/>; null adds none.</summary>
  public System.Func<MotionGlow?>? Glow { get; init; }

  /// <summary>True for a smithing work item's mesh, as <c>ItemWorkItem.GenMesh</c> makes it: it is drawn by itself as
  /// <see cref="HeatShader.BeginWork"/> draws it, hot or cold, each vertex's glow-sub byte kept, at the temperature
  /// <see cref="Glow"/> states in <see cref="MotionGlow.WorkTempC"/>, 0 when it states none. <see cref="Glow"/>'s
  /// level and colour are not read. The game's survival mod must be loaded.</summary>
  public bool WorkItem { get; init; }
}
