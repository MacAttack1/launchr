using System.Text.Json.Serialization;
namespace Nightglass.Contracts;

public enum OperatingMode { Gaming, Desktop }

/// <summary>Actions a hardware button can be bound to.</summary>
public enum SystemAction { QuickMenu, ToggleMode, GamingMode, DesktopMode, Settings, PerformanceOverlay, SystemInfo, PowerMenu, Home, MainMenu, Screenshot, PressKey }

public enum PowerAction { Sleep, Restart, ShutDown, SignOut, RestartToRecovery }

/// <summary>Messages on the session pipe: one JSON object per line, in both directions.</summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(LauncherReady), "launcherReady")]
[JsonDerivedType(typeof(SwitchModeRequest), "switchMode")]
[JsonDerivedType(typeof(LaunchGameRequest), "launchGame")]
[JsonDerivedType(typeof(StopGameRequest), "stopGame")]
[JsonDerivedType(typeof(OpenStoreRequest), "openStore")]
[JsonDerivedType(typeof(StoreDoneRequest), "storeDone")]
[JsonDerivedType(typeof(PowerRequest), "power")]
[JsonDerivedType(typeof(ReloadBindingsRequest), "reloadBindings")]
[JsonDerivedType(typeof(LearnButtonRequest), "learnButton")]
[JsonDerivedType(typeof(ModeChanged), "modeChanged")]
[JsonDerivedType(typeof(ActionTriggered), "action")]
[JsonDerivedType(typeof(GameStarted), "gameStarted")]
[JsonDerivedType(typeof(GameEnded), "gameEnded")]
[JsonDerivedType(typeof(ButtonLearned), "buttonLearned")]
[JsonDerivedType(typeof(RequestFailed), "failed")]
public abstract record SessionMessage;

// Launcher to session
public sealed record LauncherReady(int ProcessId) : SessionMessage;
public sealed record SwitchModeRequest(OperatingMode Mode) : SessionMessage;
public sealed record LaunchGameRequest(string GameKey, string Title, LaunchSpec Launch) : SessionMessage;
public sealed record StopGameRequest(bool Force) : SessionMessage;
/// <summary>Starts a store's own program. It is not a game: nothing waits for it to end, and games can start meanwhile.</summary>
public sealed record OpenStoreRequest(string Name, LaunchSpec Launch) : SessionMessage;
public sealed record StoreDoneRequest : SessionMessage;
public sealed record PowerRequest(PowerAction Action) : SessionMessage;
public sealed record ReloadBindingsRequest : SessionMessage;
public sealed record LearnButtonRequest : SessionMessage;

// Session to launcher
public sealed record ModeChanged(OperatingMode Mode) : SessionMessage;
public sealed record ActionTriggered(SystemAction Action) : SessionMessage;
public sealed record GameStarted(string GameKey, string Title) : SessionMessage;
public sealed record GameEnded(string GameKey, double Seconds) : SessionMessage;
/// <param name="ButtonId">Null when nothing was pressed before the time limit.</param>
public sealed record ButtonLearned(string? ButtonId, string? DisplayName) : SessionMessage;
public sealed record RequestFailed(string Message) : SessionMessage;
