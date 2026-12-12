# Emir Remote

Shared Android + Windows remote-support client with a cloud signaling service.

## Repository layout
- `src/EmirRemote.App`: .NET MAUI shared application (Android + Windows).
- `src/EmirRemote.Server`: ASP.NET Core signaling/API host.

## Current milestone
This is the initial, build-oriented project scaffold. It includes a shared device-pairing UI and a health endpoint. It does **not** yet stream screens or send remote input.

## Requirements
- .NET 10 SDK
- .NET MAUI workload: `dotnet workload install maui`
- Android SDK for Android builds
- Visual Studio 2022 with .NET MAUI and Windows development workloads (recommended)

## Build
Restore:
```powershell
dotnet workload restore
dotnet restore EmirRemote.sln
```

Windows:
```powershell
dotnet build src/EmirRemote.App/EmirRemote.App.csproj -f net10.0-windows10.0.19041.0
```

Android:
```powershell
dotnet build src/EmirRemote.App/EmirRemote.App.csproj -f net10.0-android
```

Run the signaling service locally:
```powershell
dotnet run --project src/EmirRemote.Server
```
Health endpoint: `http://localhost:5080/health` (actual local port may be shown by ASP.NET Core).

## Security roadmap
Before public deployment, add authenticated accounts, short-lived one-time pairing codes, per-device authorization, rate limits, TLS, and audit-safe session lifecycle. Screen capture and remote input must require explicit consent on the target device, a visible session indicator, and an immediate disconnect control.

WebRTC media transport and TURN deployment are planned for a later milestone. Never expose an unauthenticated signaling relay to the public internet.
