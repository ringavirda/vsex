using System.Collections.Generic;
using Vintagestory.API.Common;

namespace ExpandedLib.Blocks;

/// <summary>A block whose shape holds elements the standing part does not draw, such as the other half of a keyed
/// shaft lip. <c>BEBehaviorMotion</c> and the see-through preview both leave them out. Every name is an element's own
/// name at any depth of the shape, case ignored, and cuts the element's children too.</summary>
public interface IUndrawnElements {
  /// <summary>The elements never drawn, whatever the part holds.</summary>
  /// <param name="world">The world the block is registered in.</param>
  /// <returns>Element names; empty when the whole shape may be drawn.</returns>
  IReadOnlyList<string> Undrawn(IWorldAccessor world);

  /// <summary>The elements the part just built leaves out until something is fitted, lit or filled. Only the preview
  /// reads them: the block entity hides its own by what it holds.</summary>
  IReadOnlyList<string> UndrawnAtRest => [];
}
