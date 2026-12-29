using System.Text;
using ExpandedLib.Blocks;
using ExpandedLib.Helpers;
using ExpandedLib.Registries;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.GameContent;

namespace MinThermometer;

/// <summary>A wall thermometer that keeps the lowest temperature read at its cell since it was last
/// set; a right-click sets it to the temperature now.</summary>
[BlockEntityRegister]
public class BlockEntityMinThermometer : ExBlockEntity, IInteractable {
  [Persist]
  private float _lowest = float.MaxValue;

  [Persist]
  private double _lowestHour;

  // The calendar hour last read; not saved, so a load reads at once.
  private long _readHour = -1;

  public override void Initialize(ICoreAPI api) {
    base.Initialize(api);
    if (api.Side == EnumAppSide.Server) {
      Read(0);
      RegisterGameTickListener(Read, 3000);
    }
  }

  private void Read(float dt) {
    long hour = (long)Api.World.Calendar.TotalHours;
    if (hour == _readHour)
      return;
    _readHour = hour;
    float now = Now();
    if (now < _lowest)
      Set(now);
  }

  private void Set(float temperature) {
    _lowest = temperature;
    _lowestHour = Api.World.Calendar.TotalHours;
    MarkDirty();
  }

  private float Now() => Api.World.BlockAccessor.GetClimateAt(Pos).Temperature;

  public bool OnBlockInteractStart(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel,
    ref EnumHandling handling
  ) {
    handling = EnumHandling.PreventSubsequent;
    if (world.Side == EnumAppSide.Server)
      Set(Now());
    return true;
  }

  public override void GetBlockInfo(IPlayer forPlayer, StringBuilder dsc) {
    base.GetBlockInfo(forPlayer, dsc);
    int hours = (int)(Api.World.Calendar.TotalHours - _lowestHour);
    dsc.AppendLine(Lang.Get("minthermometer:now", Degrees(Now())))
      .AppendLine(Lang.Get("minthermometer:lowest", Degrees(_lowest), hours));
  }

  private static string Degrees(float celsius) {
    string text = ExMeasure.Temperature(celsius);
    return text.StartsWith('-')
      ? Lang.Get("minthermometer:below-zero", text[1..])
      : text;
  }
}
