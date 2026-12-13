# Emir Remote

Android + Windows remote-assistance project. The device that enters the one-time code is the controller; the device that displays the code is the target.

## Implemented in the current milestone
- SignalR connection and ping.
- Short-lived, single-use six-digit pairing codes.
- Target-side pairing approval/rejection.
- Separate target-side remote-control approval/rejection.
- Controller/target roles are explicit.
- Control permission is revoked when the session ends or a device disconnects.
- WebRTC offer/answer/ICE signaling relay for a future peer-to-peer media path.
- Consent-gated pointer and limited keyboard input relay, with coordinate/key validation and a basic per-second rate limit.

## Not implemented yet
- No live screen capture or video stream is currently produced.
- No platform input injection is connected to the incoming pointer/key events.
- WebRTC signaling is present, but a WebRTC media client, Android MediaProjection foreground service, Windows screen-capture implementation, and platform-specific user-approved input adapters are still required.
- The current in-memory pairing state is intended for a single server instance and is not production-grade authentication.

Do not treat this build as a working remote desktop yet. The target device must always explicitly approve control, show a visible active-session indicator, and provide a clear stop control. Android screen capture must use the system MediaProjection consent prompt; Android touch control requires the user to explicitly enable an Accessibility service in Android Settings. Windows capture/control must be visible to the local user.

## Requirements
- .NET 10 SDK
- .NET MAUI workload
- Android SDK for Android builds
- Visual Studio 2022 with .NET MAUI and Windows development workloads (recommended)

## Run the server locally
```powershell
dotnet run --project src/EmirRemote.Server --urls http://0.0.0.0:5080
```

Check `/health` and `/`. For cloud use, deploy behind HTTPS. Do not expose an unauthenticated development server directly to the public internet.

## Build
```powershell
dotnet build src/EmirRemote.Server/EmirRemote.Server.csproj
dotnet workload restore
dotnet build src/EmirRemote.App/EmirRemote.App.csproj -f net10.0-android
dotnet build src/EmirRemote.App/EmirRemote.App.csproj -f net10.0-windows10.0.19041.0
```

## Safety and security
Pairing codes are temporary, not user authentication. Before public use, add authenticated accounts, robust authorization, abuse protection, persistent session coordination, and security review. Never implement hidden access, permission bypass, keylogging, or arbitrary command execution.
