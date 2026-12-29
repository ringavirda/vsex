using System;
using ExpandedLib.Definitions;

namespace IronIndustryExpanded.Items.Tools;

/// <summary>What lets a hand tool hang on a vanilla tool rack and lean against a wall, as the vanilla chisel
/// does: a rack attribute, the rack and ground transforms sized to the tool, and the wall-halves ground
/// layout one cell up.</summary>
public static class HandToolStorage {
  // The vanilla chisel's drawn length in voxels and the scale and ground scale it is seated at.
  private const double ReferenceLength = 10;
  private const double RackLength = 12.5;
  private const double GroundScale = 0.88;

  /// <summary>Makes <paramref name="def"/> a tool the vanilla rack takes and a wall holds, sized as the chisel.
  /// The shape must lie along its x axis centred on 8 in x and z, as the vanilla hand tools do.</summary>
  /// <param name="def">The item.</param>
  /// <param name="length">The drawn length of the tool in voxels, 8 to 16.</param>
  /// <param name="backFace">The height in voxels, in the shape, of the face of the tool that lies against the rack
  /// when it is drawn flat to the wall; null for a tool whose parts all lie within a voxel or two of that face.
  /// A tool with a part standing off that face (a handle, a crank) is turned half way about its length at this
  /// height, so the part stands out from the rack and the face stays where the rack holds it.</param>
  /// <returns><paramref name="def"/>.</returns>
  public static ExItemDef Rackable(
    ExItemDef def,
    double length,
    double? backFace = null
  ) {
    double scale = Math.Round(Math.Clamp(RackLength / length, 1, 1.5), 2);
    object seat = backFace is { } h
      ? (object)
        new {
          translation = new {
            x = 0,
            y = 0.61,
            z = 0,
          },
          origin = new {
            x = 0.5,
            y = Math.Round(h / 16, 4),
            z = 0.5,
          },
          rotation = new {
            x = 185,
            y = 180,
            z = -1,
          },
          scale,
        }
      : new {
        translation = new {
          x = 0,
          y = 0.61,
          z = 0,
        },
        rotation = new {
          x = 5,
          y = 180,
          z = -1,
        },
        scale,
      };
    return def.Attribute("rackable", true)
      .Attribute("toolrackTransform", seat)
      .Attribute(
        "groundStorageTransform",
        new {
          translation = new {
            x = 0,
            y = -0.06,
            z = 0.025,
          },
          rotation = new {
            x = 26,
            y = 88,
            z = -87,
          },
          scale = Math.Round(
            Math.Clamp(GroundScale * ReferenceLength / length, 0.6, 1),
            2
          ),
        }
      )
      .Behavior(
        "GroundStorable",
        new {
          layout = "WallHalves",
          wallOffY = 1,
          ctrlKey = true,
          selectionBox = new {
            x1 = 0,
            y1 = 0,
            z1 = 0,
            x2 = 1,
            y2 = 0.1,
            z2 = 1,
          },
          collisionBox = new {
            x1 = 0,
            y1 = 0,
            z1 = 0,
            x2 = 0,
            y2 = 0,
            z2 = 0,
          },
        }
      );
  }
}
