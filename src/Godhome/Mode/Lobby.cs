namespace Godhome;

internal static class Lobby
{
    internal const string Scene = "Weave_07";
    internal const string Marker = "RestBench";
    internal static bool Is(string scene) => scene == Scene;
    internal static bool Ready => Sanctum.Built && !Sanctum.Busy;
}
