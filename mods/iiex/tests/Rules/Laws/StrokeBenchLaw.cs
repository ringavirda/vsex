using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using ExpandedLib.Catalogues;
using ExpandedLib.Industry.Benches;
using ExpandedLib.Industry.Forming;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>One bench under every machine of the <c>strokes</c> work and every entity that counts strokes, one machine
/// under every roll set, and no job's code written whole in a forming block entity or process or bill source. The
/// mill's work is <c>rolling</c>, so the bench rules pass it over.</summary>
[Collection(SharedIiex.Name)]
public class StrokeBenchLaw(SharedIiex shared) {
  private const string Mill = "iiex:rollingmill";

  private static readonly Dictionary<string, string> None = new();

  // One line per stroke machine without a bench under each of its blocks, and per bench block that not exactly one
  // machine names.
  public static IEnumerable<string> Unbenched(
    IReadOnlyCollection<JobMachine> machines,
    IReadOnlyCollection<(Block Block, Type? Entity)> blocks
  ) {
    static bool Bench(Type? t) =>
      t != null && typeof(BlockEntityMpBench).IsAssignableFrom(t);
    foreach (
      JobMachine machine in machines.Where(m => m.Work == StrokesWork.SchemaId)
    ) {
      var worked = blocks.Where(b => machine.IsWorkedBy(b.Block)).ToList();
      if (worked.Count == 0)
        yield return $"{machine.Key}: no block";
      foreach (var (block, entity) in worked)
        if (!Bench(entity))
          yield return $"{machine.Key}: {block.Code} has no stroke bench";
    }
    foreach (var (block, _) in blocks.Where(b => Bench(b.Entity))) {
      int named = machines.Count(m => m.IsWorkedBy(block));
      if (named != 1)
        yield return $"{block.Code}: named by {named} machine files";
    }
  }

  private static readonly Regex UsesRollSets = new(@"\bRollSet(Spec|Item|s)\b");

  private static readonly Regex BlockClass = new(
    @"\bclass\s+(?<name>\w+)(\s*\([^)]*\))?\s*:\s*Block\w*"
  );

  // One line per block or block entity class that reads roll sets and is not the mill's.
  public static IEnumerable<string> OtherRollers(
    IEnumerable<(string File, string Text)> sources,
    JobMachine? mill,
    IReadOnlyCollection<(Block Block, Type? Entity)> blocks
  ) {
    foreach (var (file, text) in sources) {
      if (!UsesRollSets.IsMatch(text))
        continue;
      foreach (Match m in BlockClass.Matches(text)) {
        string name = m.Groups["name"].Value;
        var held = blocks
          .Where(b => b.Block.GetType().Name == name || b.Entity?.Name == name)
          .ToList();
        if (held.Count == 0 || held.Any(b => mill?.IsWorkedBy(b.Block) != true))
          yield return $"{file}: {name} is not the rolling mill's";
      }
    }
  }

  private static readonly Regex CountsStrokes = new(@"\bStroke(Jobs|Cut)\b");

  private static readonly Regex EntityClass = new(
    @"\bclass\s+(?<name>\w+)(\s*\([^)]*\))?\s*:\s*BlockEntity\w*"
  );

  // One line per block entity class that names the strokes work and is no stroke bench.
  public static IEnumerable<string> OwnStrokes(
    IEnumerable<(string File, string Text)> sources,
    IReadOnlyCollection<(Block Block, Type? Entity)> blocks
  ) =>
    sources
      .Where(s => CountsStrokes.IsMatch(s.Text))
      .SelectMany(s =>
        EntityClass
          .Matches(s.Text)
          .Select(m => m.Groups["name"].Value)
          .Where(name =>
            !blocks.Any(b =>
              b.Entity?.Name == name
              && typeof(BlockEntityMpBench).IsAssignableFrom(b.Entity)
            )
          )
          .Select(name => $"{s.File}: {name} is not a stroke bench")
      );

  private static readonly Regex Judged = new(
    @"\bclass\s+\w+(\s*\([^)]*\))?\s*:[^{]*?\b(BlockEntity\w*|IProcessTextSource|IBillSource)\b"
  );

  private static readonly Regex Literal = new(@"""(?<text>[^""\r\n]*)""");

  // One line per job code written in a block entity or a process or bill source.
  public static IEnumerable<string> NamedCodes(
    IEnumerable<(string File, string Text)> sources,
    IReadOnlySet<string> codes
  ) =>
    sources
      .Where(s => Judged.IsMatch(s.Text))
      .SelectMany(s =>
        Literal
          .Matches(s.Text)
          .Select(m => m.Groups["text"].Value)
          .Where(codes.Contains)
          .Select(code => $"{s.File}: {code}")
      );

  private static IEnumerable<(string File, string Text)> Sources(
    params string[] under
  ) {
    string root = Path.Combine([RepoPaths.Mod("iiex"), "src", .. under]);
    return Directory
      .EnumerateFiles(root, "*.cs", SearchOption.AllDirectories)
      .Where(f =>
        !f.Contains(
          $"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"
        )
        && !f.Contains(
          $"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"
        )
      )
      .Select(f =>
        (Path.GetRelativePath(root, f).Replace('\\', '/'), File.ReadAllText(f))
      );
  }

  private List<(Block Block, Type? Entity)> Blocks() {
    TestWorld world = shared.World;
    return
    [
      .. world
        .World.Blocks.Where(b => b?.Code != null)
        .Select(b =>
          (
            b,
            b.EntityClass == null
              ? null
              : world
                .Api.ClassRegistry.CreateBlockEntity(b.EntityClass)
                ?.GetType()
          )
        ),
    ];
  }

  // Fails when a stroke machine's blocks have an entity of their own, or a bench has no machine file or two
  // (mutant: the shear's blocktype given the rolling mill's entity).
  [Fact]
  public void Every_stroke_machine_runs_on_the_one_bench() {
    var blocks = Blocks();
    JobMachine[] machines = [.. JobRegistry.Shared.Machines];
    Premise.NotEmpty(
      machines.Where(m => m.Work == StrokesWork.SchemaId),
      "stroke machines"
    );
    FindingLists.Assert(Unbenched(machines, blocks), None, None, f => f);
  }

  // Fails when an entity outside the bench picks its own stroke job or cut (mutant: StrokeCut named in
  // BlockEntityRollingMill).
  [Fact]
  public void Every_entity_that_counts_strokes_is_the_bench() {
    var sources = Sources().ToList();
    Premise.NotEmpty(
      sources.Where(s =>
        CountsStrokes.IsMatch(s.Text) && EntityClass.IsMatch(s.Text)
      ),
      "entities that count strokes"
    );
    FindingLists.Assert(OwnStrokes(sources, Blocks()), None, None, f => f);
  }

  // Fails when a second machine's block reads a roll set (mutant: BlockShear naming RollSetSpec).
  [Fact]
  public void Every_roll_set_reader_is_the_rolling_mill() {
    var blocks = Blocks();
    var sources = Sources().ToList();
    Premise.NotEmpty(
      sources.Where(s => UsesRollSets.IsMatch(s.Text)),
      "roll set readers"
    );
    FindingLists.Assert(
      OtherRollers(sources, JobRegistry.Shared.Machine(Mill), blocks),
      None,
      None,
      f => f
    );
  }

  // Fails when a forming entity or source names a job's piece or product (mutant: "iiex:nailplate" written in
  // BlockEntityShear).
  [Fact]
  public void No_forming_entity_or_source_names_a_job_code() {
    _ = shared.World;
    HashSet<string> codes =
    [
      .. JobRegistry
        .Shared.Machines.Where(m =>
          m.Work is StrokesWork.SchemaId or RollingWork.SchemaId
        )
        .SelectMany(m => JobRegistry.Shared.JobsOf(m.Key))
        .SelectMany(j => j.Inputs.Concat(j.Outputs))
        .Select(s => s.Code),
    ];
    Premise.NotEmpty(codes, "job codes");
    var sources = Sources("BlockStructures", "Forming")
      .Concat(Sources("Text"))
      .ToList();
    Premise.NotEmpty(
      sources.Where(s => Judged.IsMatch(s.Text)),
      "forming entities and sources"
    );
    Premise.NotEmpty(
      sources.Where(s =>
        Judged.IsMatch(s.Text) && s.Text.Contains("IProcessTextSource")
      ),
      "process text sources"
    );
    FindingLists.Assert(NamedCodes(sources, codes), None, None, f => f);
  }

  private static JobMachine Machine(string key, string block) =>
    new(
      key,
      "",
      "",
      [block],
      StrokesWork.SchemaId,
      "mill",
      new Dictionary<string, JobSeat>(),
      []
    );

  private static Block Of(string code) =>
    TestBlocks.Configure(new Block(), code, 1);

  [Fact]
  [PlantedDefect(typeof(StrokeBenchLaw), nameof(Unbenched))]
  public void A_bench_and_a_machine_that_do_not_meet_are_found() =>
    Assert.Equal(
      [
        "a:none: no block",
        "a:own: a:own has no stroke bench",
        "a:loose: named by 0 machine files",
      ],
      Unbenched(
        [Machine("a:none", "a:gone"), Machine("a:own", "a:own")],
        [
          (Of("a:own"), typeof(BlockEntity)),
          (Of("a:loose"), typeof(BlockEntityMpBench)),
        ]
      )
    );

  private sealed class OwnEntity : BlockEntity;

  [Fact]
  [PlantedDefect(typeof(StrokeBenchLaw), nameof(OwnStrokes))]
  public void An_entity_with_its_own_stroke_count_is_found() =>
    Assert.Equal(
      ["Own.cs: OwnEntity is not a stroke bench"],
      OwnStrokes(
        [
          (
            "Own.cs",
            "class OwnEntity : BlockEntity { void F() => StrokeJobs.For(); }"
          ),
          (
            "Bench.cs",
            "class BlockEntityMpBench : BlockEntity { float a = StrokeCut.Arc(); }"
          ),
          ("Text.cs", "class Text { void F() => StrokeJobs.For(); }"),
        ],
        [
          (Of("a:own"), typeof(OwnEntity)),
          (Of("a:bench"), typeof(BlockEntityMpBench)),
        ]
      )
    );

  [Fact]
  [PlantedDefect(typeof(StrokeBenchLaw), nameof(OtherRollers))]
  public void A_roll_set_read_outside_the_mill_is_found() =>
    Assert.Equal(
      ["Own.cs: BlockOwn is not the rolling mill's"],
      OtherRollers(
        [
          ("Own.cs", "class BlockOwn : BlockEntity { RollSetSpec? _set; }"),
          ("Plain.cs", "class BlockPlain : Block { }"),
        ],
        Machine(Mill, "a:mill"),
        [(Of("a:own"), null)]
      )
    );

  [Fact]
  [PlantedDefect(typeof(StrokeBenchLaw), nameof(NamedCodes))]
  public void A_job_code_in_an_entity_is_found() =>
    Assert.Equal(
      ["Own.cs: a:pin"],
      NamedCodes(
        [
          ("Own.cs", "class Own : BlockEntity { string s = \"a:pin\"; }"),
          ("Items.cs", "class Items { string s = \"a:pin\"; }"),
        ],
        new HashSet<string> { "a:pin" }
      )
    );
}
