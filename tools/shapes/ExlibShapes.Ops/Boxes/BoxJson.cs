using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace ExpandedLib.Shapes.Ops.Boxes;

/// <summary>The JSON the server answers with. Boxes are sixteenths of the cell, cells are offsets.</summary>
public static class BoxJson {
  /// <summary>A block's summary: stages, controls, plan name, <c>layout</c> (the file the block is saved to, its type,
  /// the other types that share it; null when it has none), the dirty flag, the cells that differ from the saved layout
  /// (<c>unsavedCells</c>), when the draft was first written (<c>draftSince</c>, null when none) and each refit slot
  /// with its choices and the choice the finished stage draws (<c>refits: [{slot, choices, drawn}]</c>) and each refit
  /// of the construction with its stages, each at its index in <c>stageNames</c>
  /// (<c>upgrades: [{name, slot, need, stages: [{name, index}]}]</c>).</summary>
  public static JObject Machine(BoxSession s) =>
    new() {
      ["machine"] = s.Doc.Machine,
      ["stages"] = s.Sheet.FinishedStage + 1,
      ["stageNames"] = new JArray(s.Doc.Stages ?? []),
      ["finishedStage"] = s.Sheet.FinishedStage,
      ["readOnly"] = s.Doc.ReadOnly,
      ["readOnlyReason"] = s.Sheet.ReadOnly,
      ["layout"] =
        s.LayoutPath == null
          ? null
          : new JObject {
            ["file"] = s.LayoutPath,
            ["type"] = s.Sheet.Type,
            ["sharedWith"] = new JArray(s.SharedWith),
          },
      ["dirty"] = s.Dirty,
      ["canUndo"] = s.CanUndo,
      ["canRedo"] = s.CanRedo,
      ["cells"] = s.Doc.Cells.Count,
      ["unsavedCells"] = new JArray(s.UnsavedCells.Select(c => new JArray(c))),
      ["draftSince"] = s.DraftSince?.ToString("o"),
      ["refits"] = new JArray(
        (s.Sheet.Refits ?? []).Select(r => new JObject {
          ["slot"] = r.Slot,
          ["choices"] = new JArray(r.Choices.Select(c => c.Name)),
          ["drawn"] = r.DrawnIn([
            .. s.Sheet.Drawn[s.Sheet.FinishedStage].Select(p => (string)p!),
          ]),
        })
      ),
      ["upgrades"] = new JArray(
        s.Refits.Select(r => new JObject {
          ["name"] = r.Name,
          ["slot"] = r.Slot,
          ["need"] = r.Need,
          ["stages"] = new JArray(
            r.Stages.Select(t => new JObject {
              ["name"] = t.Name,
              ["index"] = t.Index,
            })
          ),
        })
      ),
      ["controls"] = new JArray(
        s.Doc.Controls.Select(c => new JObject {
          ["id"] = c.Id,
          ["kind"] = c.Kind,
          ["stage"] = c.Stage,
          ["words"] = c.Words,
          ["tracked"] = c.Tracked,
          ["within"] = c.Within,
          ["form"] = ControlForm.For(c, s.Doc.Controls) is { } form
            ? new JObject { ["of"] = form.Of, ["name"] = form.Name }
            : null,
        })
      ),
    };

  /// <summary>The document: every cell with its boxes and uids, and <c>outerFaces</c>, the letters of the faces no
  /// other cell stands against; a pinned cell also carries <c>generated</c>, the boxes it was opened with.</summary>
  public static JObject Document(BoxSession s) =>
    new() {
      ["machine"] = s.Doc.Machine,
      ["readOnly"] = s.Doc.ReadOnly,
      ["dirty"] = s.Dirty,
      ["canUndo"] = s.CanUndo,
      ["canRedo"] = s.CanRedo,
      ["cells"] = new JArray(
        s.Doc.Cells.Select(
          (c, i) => {
            JObject o = Cell(c);
            o["outerFaces"] = BoxOps.OuterFaces(s.Doc, c);
            o["generated"] = c.Pinned ? Cell(s.Doc.Measured[i])["boxes"] : null;
            return o;
          }
        )
      ),
    };

  /// <summary>One cell with its boxes, door flags and <c>attachFaces</c> (null without the key); a box carries its three switches. A Particle box that is another
  /// box's particle switch is not listed.</summary>
  public static JObject Cell(Cell c) =>
    new() {
      ["at"] = new JArray(c.X, c.Y, c.Z),
      ["pinned"] = c.Pinned,
      ["attachFaces"] = c.AttachFaces,
      ["boxes"] = new JArray(
        c.Boxes.Where(b => !BoxDoes.IsRecord(c, b))
          .Select(b => new JObject {
            ["uid"] = b.Uid,
            ["kind"] = b.Kind.ToString().ToLowerInvariant(),
            ["box"] = new JArray(b.Box),
            ["control"] = b.Control,
            ["leaf"] = b.Leaf,
            ["stage"] = b.Stage,
            ["until"] = b.Until,
            ["collides"] = BoxDoes.Collides(c, b),
            ["selects"] = BoxDoes.Selects(b),
            ["particles"] = BoxDoes.Particles(c, b),
          })
      ),
      ["doors"] = new JArray(
        c.OpenCollides.Select(d => new JObject {
          ["control"] = d.Key,
          ["openCollides"] = d.Value,
        })
      ),
    };

  /// <summary>The composed boxes of every cell for the states, with the unbound controls and the findings.</summary>
  public static JObject Composed(
    BoxSession s,
    Func<string, ControlState> state,
    Built? stage = null
  ) {
    JArray Placed(IEnumerable<Placed> boxes) =>
      new(
        boxes.Select(p => new JObject {
          ["box"] = new JArray(p.Box),
          ["uid"] = p.Uid,
          ["id"] = p.Id,
        })
      );
    IReadOnlyDictionary<string, string> within = Compose.Within(s.Doc);
    return new JObject {
      ["cells"] = new JArray(
        s.Doc.Cells.Select(c => {
          ComposedCell composed = Compose.Of(
            c,
            state,
            s.Doc.KeepEmpty,
            within,
            stage
          );
          return new JObject {
            ["at"] = new JArray(c.X, c.Y, c.Z),
            ["collision"] = Placed(composed.Collision),
            ["selection"] = Placed(composed.Selection),
            ["particle"] = Placed(composed.Particle),
          };
        })
      ),
      ["red"] = new JArray(Compose.Unbound(s.Doc)),
      ["findings"] = new JArray(
        Compose
          .Findings(s.Doc)
          .Select(f => new JObject {
            ["code"] = f.Code,
            ["uid"] = f.Uid,
            ["message"] = f.Message,
          })
      ),
    };
  }

  /// <summary>A pick answer.</summary>
  public static JObject Picked(PickResult r) =>
    new() {
      ["uid"] = r.Uid,
      ["distance"] = r.Distance,
      ["tie"] = new JArray(r.Tie),
    };
}
