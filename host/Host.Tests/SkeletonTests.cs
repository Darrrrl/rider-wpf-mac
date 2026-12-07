namespace Host.Tests;

public class SkeletonTests
{
    [Fact]
    public void HostStartsAndExitsCleanly() => Assert.Equal(0, Program.Main([]));
}
