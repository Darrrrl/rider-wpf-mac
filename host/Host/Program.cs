namespace Host;

public static class Program
{
    public const int ProtocolVersion = 1;

    public static int Main(string[] args)
    {
        Console.WriteLine($"rider-wpf-mac designer host, protocol {ProtocolVersion}");
        return 0;
    }
}
