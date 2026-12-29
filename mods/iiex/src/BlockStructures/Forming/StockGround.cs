using System;
using System.Collections.Generic;
using ExpandedLib.Definitions;
using ExpandedLib.Industry.Forming;
using ExpandedLib.Storage;
using IronIndustryExpanded.BlockStructures.Forming.Items;

namespace IronIndustryExpanded.BlockStructures.Forming;

/// <summary>Gives stock, rolled bars and the puddled ball vanilla's <c>GroundStorable</c> by the class
/// <see cref="ExStorage.Classify"/> puts their size in. The shapes are drawn lying flat, centred on the cell with
/// their length along z, so no item carries a ground transform.</summary>
public static class StockGround {
  /// <summary>Longest piece two of which lie side by side in a cell, in voxels.</summary>
  public const double LongestHalf = 16;

  /// <summary>The folder of the generated pile models, as a shape location.</summary>
  public const string PileFolder = "iiex:block/pile/";

  /// <summary>The texture code of a pile model's boxes.</summary>
  public const string PileTexture = "metal";

  /// <summary>The layout of a stock piece. A form a roll set takes is classed by the longest piece of it that lies in
  /// a slot, as rolling lengthens it; <see cref="CollectibleBehaviorStockFits"/> refuses the pieces over one
  /// block.</summary>
  /// <param name="form">The form; its widest rolled width is <see cref="StockForm.MaxWidth"/>.</param>
  /// <param name="rolls">Whether a roll set takes the form.</param>
  public static StorageSpec SpecOf(StockForm form, bool rolls) =>
    ExStorage.Classify(
      new StorageFacts(
        rolls ? Math.Max(form.BaseLength, LongestHalf) : form.BaseLength,
        form.MaxWidth,
        form.BaseThickness,
        1,
        1,
        StockPiece: true
      )
    );

  /// <summary>Adds the refusal of a piece over one block and, where <paramref name="spec"/> has a layout, the layout,
  /// or the exemption <paramref name="spec"/> names; the refusal comes first, so it is asked first.</summary>
  public static ExItemDef Piece(ExItemDef def, StorageSpec spec) {
    def.Behavior<CollectibleBehaviorStockFits>();
    return spec.Layout == null
      ? ExStorage.Exempt(def, spec.Reason!)
      : Lay(def, spec);
  }

  /// <summary>Adds the GroundStorable of <paramref name="spec"/>.</summary>
  /// <param name="def">The item.</param>
  /// <param name="spec">A spec with a layout.</param>
  /// <param name="pile">The pile model's name under <see cref="PileFolder"/>; read for a <c>Pile</c> class
  /// only.</param>
  /// <param name="texture">The texture of the pile's boxes; read with <paramref name="pile"/>.</param>
  public static ExItemDef Lay(
    ExItemDef def,
    StorageSpec spec,
    string? pile = null,
    string? texture = null
  ) =>
    def.Behavior(
      "GroundStorable",
      ExStorage.GroundProps(
        spec,
        "game:sounds/block/ingot",
        pile == null ? null : PileFolder + pile,
        texture == null
          ? null
          : new Dictionary<string, string> { [PileTexture] = texture }
      )
    );
}
