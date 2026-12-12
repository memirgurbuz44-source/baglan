# Emir Remote

Shared Android + Windows remote-support client with a cloud signaling service.

## Current milestone
The Android/Windows app can now connect to the ASP.NET Core SignalR endpoint and call a server ping. The server exposes:
- `GET /` — service status
- `GET /health` — health check
- `/signal` — SignalR hub; currently only a connectivity ping is enabled

Remote screen streaming, pairing, and remote input are not enabled yet.

## Requirements
- .NET 10 SDK
- .NET MAUI workload: `dotnet workload install maui`
- Android SDK for Android builds
- Visual Studio 2022 with .NET MAUI and Windows development workloads (recommended)

## Run the server locally
From the repository root:
```powershell
dotnet run --project src/EmirRemote.Server --urls http://0.0.0.0:5080
```
Then check:
- `http://localhost:5080/health`
- `http://localhost:5080/`

For a phone on the same Wi-Fi, use your PC's LAN IPv4 address, for example `http://192.168.1.20:5080`. Allow the server through Windows Firewall on a private network if Windows asks. Do not expose this temporary HTTP development server directly to the public internet.

## Connect from the app
1. Start the server.
2. Open Emir Remote on Android or Windows.
3. Enter the server base URL (for local testing, use the PC LAN address).
4. Tap **Sunucuya bağlan**. A successful connection displays the server name and time.

For cloud use, deploy the ASP.NET Core server behind HTTPS and enter its HTTPS base URL in the app. A real cloud hostname and deployment provider are not configured in this repository yet.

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

Server:
```powershell
dotnet build src/EmirRemote.Server/EmirRemote.Server.csproj
```

## Security boundary
This milestone verifies connectivity only. Before public deployment or device pairing, add authenticated accounts, short-lived one-time pairing codes, per-device authorization, rate limits, TLS, and session lifecycle controls. Screen capture and remote input must require explicit consent on the target device, a visible session indicator, and an immediate disconnect control. Never expose an unauthenticated remote-control relay to the public internet.
