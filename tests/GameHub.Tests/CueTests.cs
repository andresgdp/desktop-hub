using GameHub.Core;

namespace GameHub.Tests;

public class CueTests
{
    [Fact]
    public void AFastWheelDoesNotPileTicksUp()
    {
        var gate = new CueGate();
        Assert.Equal(4, Enumerable.Range(0, 100).Count(ms => gate.Allows(Cue.Tick, 5000 + ms)));
    }

    [Fact]
    public void LaunchingAGameIsNotSpoiledByTheBarThatCloses()
    {
        var gate = new CueGate();
        Assert.True(gate.Allows(Cue.Launch, 5000));
        Assert.False(gate.Allows(Cue.Unstage, 5001));
        Assert.False(gate.Allows(Cue.Close, 5700));
        Assert.True(gate.Allows(Cue.Close, 6000));
    }

    [Fact]
    public void WhatTheUserFinishesIsHeardEvenRightAfterOpening()
    {
        var gate = new CueGate();
        Assert.True(gate.Allows(Cue.Open, 5000));
        Assert.False(gate.Allows(Cue.Brush, 5200));
        Assert.True(gate.Allows(Cue.Done, 5200));
    }
}
