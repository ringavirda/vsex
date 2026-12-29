using System.Collections.Generic;
using ExpandedLib.Events;
using ExpandedLib.Testing;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>Pins the event hub: a raise reaches its subscribers with what was raised. Fails when a subscriber is
/// not called.</summary>
public sealed class ExEventsTests {
  [Fact]
  public void A_raise_calls_a_subscriber_until_it_leaves() {
    using var world = new TestWorld();
    var raised = new HandAssemblyGesture(
      world.World,
      Substitute.For<IPlayer>(),
      "fit",
      new BlockPos(1, 2, 3),
      "iiex:pulley",
      null
    );
    var heard = new List<HandAssemblyGesture>();
    void Hear(HandAssemblyGesture done) {
      if (done.World == world.World)
        heard.Add(done);
    }

    ExEvents.HandAssembly += Hear;
    try {
      ExEvents.Raise(raised);
    } finally {
      ExEvents.HandAssembly -= Hear;
    }
    ExEvents.Raise(raised);

    Assert.Equal([raised], heard);
  }
}
