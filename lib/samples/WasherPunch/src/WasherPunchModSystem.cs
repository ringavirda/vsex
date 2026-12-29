using System.Collections.Generic;
using ExpandedLib.Catalogues;
using ExpandedLib.Industry.Machining;
using ExpandedLib.Registries;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;

namespace WasherPunch;

/// <summary>Registers this assembly's attribute-marked classes and code-first definitions via
/// <see cref="ExModSystem"/>, and adds the meteoric plate's job to the drilling machine's from C#. The
/// press's jobs are in <c>config/jobs/press/</c> and the drill's iron job in <c>config/jobs/drill/</c>.</summary>
public class WasherPunchModSystem : ExModSystem {
  /// <summary>The press's machine key, as its <c>config/jobmachines</c> file and jobs name it.</summary>
  public const string Machine = "washerpunch:press";

  /// <summary>The drilling machine's key, as its <c>config/jobmachines</c> file and jobs name it.</summary>
  public const string Drill = "washerpunch:drill";

  /// <summary>Washers one plate gives: a punch cuts through the plate, so the plate's 9 x 9 face over
  /// the washer's 2 x 2 outer square, rounded down. The press makes one a stroke.</summary>
  public const int WashersPerPlate = 20;

  /// <summary>Mass the drilling machine cuts from one plate, kg: four holes 0.5 voxel across through a
  /// plate 1 voxel thick, 4 x pi/4 x 0.25 x 1 voxel3 at 0.000244 m3 a voxel3 and 7810 kg/m3 of wrought
  /// iron. The drilledplate shape draws each hole as a 0.5 voxel square, the nearest a voxel shape gets to round.</summary>
  public const float DrilledKg = 1.5f;

  /// <summary>Temper the meteoric plate asks of the bit: steel's.</summary>
  public const int MeteoricMinTier = 2;

  protected override void OnStart(ICoreAPI api) {
    JobRegistry.Contributors.Register(loaded => {
      foreach (
        JobProblem problem in JobRegistry.Shared.Contribute([MeteoricJob()])
      )
        loaded.Logger.Error(
          "[washerpunch] {0}: {1}: {2}",
          problem.Job.Id,
          problem.Field,
          problem.Text
        );
    });
  }

  private static Job MeteoricJob() =>
    new(
      "washerpunch:drill/metalplate-meteoriciron-drilledplate-meteoriciron",
      Drill,
      [new JobStack("item", "game:metalplate-meteoriciron")],
      [new JobStack("item", "washerpunch:drilledplate-meteoriciron")],
      [],
      new JobNeeds(Tier: MeteoricMinTier),
      new JobShow(Seat: "table"),
      new JsonObject(
        new JObject {
          ["step"] = "drill",
          ["material"] = "wroughtiron",
          ["removed"] = DrilledKg,
        }
      ),
      []
    );
}
