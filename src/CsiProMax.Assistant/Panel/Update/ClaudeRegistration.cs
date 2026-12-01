namespace CsiProMax.Update;

/// <summary>
/// Sketch ProMax also ships a connector program for the Claude desktop app. CSI ProMax ships no program of its own (a
/// company PC blocks them), so there is none: the chat reaches the ETABS tools through its own connection inside this
/// window (Bridge/ChatMcp). The desktop app starts CsiProMax.dll itself with dotnet (Bridge/DesktopMcp, added to its
/// config by claude-desktop.ps1), so it needs no program of ours either.
/// </summary>
public static class ClaudeRegistration
{
    public static string ConnectorPath => "";
}
