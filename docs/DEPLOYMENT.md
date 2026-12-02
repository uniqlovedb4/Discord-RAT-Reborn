# Deployment

Build and run guide for Discord RAT Reborn. Everything here is Windows-side; the payload is
.NET Framework 4.6.1 and there is no Python, no Node, and no runtime to install on a target.

## Contents

1. [Prerequisites](#prerequisites)
2. [Build the payload](#build-the-payload)
3. [Build the builder](#build-the-builder)
4. [Deploy to a target](#deploy-to-a-target)
5. [Discord setup](#discord-setup)

## Prerequisites

- Windows 10 or 11, x64
- .NET Framework 4.6.1 or later. Preinstalled on Windows 10/11; on Windows Server it is a
  feature, install it under **Add roles and features → .NET Framework 4.6.1 Features**.
- Visual Studio 2019 with the **.NET desktop development** workload, or the MSBuild tools for
  Visual Studio 2019, which ship the 4.6.1 targeting pack.
- The repository is private. Clone it with a credential that can read it.

If `msbuild` is not on `PATH`, use the full path:

```
"C:\Program Files (x86)\Microsoft Visual Studio\2019\BuildTools\MSBuild\Current\Bin\MSBuild.exe"
```

## Build the payload

There is no solution file. Build the project directly.

```
msbuild "Discord rat\Discord rat.csproj" /p:Configuration=Release /p:Platform=AnyCPU /warnaserror
```

Output: `Discord rat\bin\Release\DiscordRAT.exe`

The five plugin assemblies are embedded in the payload at build time from
`Discord rat\Resources\`. There is no plugin download at runtime and no URL to configure, so the
payload does not care what the repository is called or whether it is reachable.

The payload is about 6.9 MB with the plugins embedded. That is the cost of a self-contained
binary; the old 144 KB build was small only because it fetched its plugins over the network.

## Build the builder

```
msbuild builder\builder.csproj /p:Configuration=Release /warnaserror
```

Output: `builder\bin\Release\builder.exe`

`dnlib.dll` must sit beside `builder.exe`. A normal build already copies it; if you move the
executable, move `dnlib.dll` with it or the builder fails at startup with
`Could not load file or assembly 'dnlib'`.

The builder also needs a compiled payload next to it. `ResolveStub()` looks for
`DiscordRAT.exe`, `Discord.rat.exe` and `Discord rat.exe` in the builder folder, its `Release`
subfolder, the current directory, and `..\..\..\..\Discord rat\bin\Release`. Build the payload
first.

## Deploy to a target

1. Run `builder.exe`, paste the bot token and the guild ID, click **Build**.
2. Choose where to save the payload. The builder writes only the file you pick; it does not
   launch it and it does not copy anything else.
3. Copy that single EXE to the target. No plugin files are needed beside it, no installer, no
   runtime.
4. Run it once. A `session-N` channel appears in the guild.

The payload writes nothing to disk on start. Persistence is opt-in through `!startup`.

## Discord setup

1. Create an application and bot at the [Discord Developer Portal](https://discord.com/developers/applications).
2. Reset the token and copy it. It is shown once.
3. Enable **MESSAGE_CONTENT** under **Bot → Privileged Gateway Intents**. Without it the bot
   connects and appears online, and every command is a no-op with no error, because content
   arrives empty.
4. Create a private server, clear `@everyone` permissions, and give your own account a role
   with **Administrator**.
5. Invite the bot with View Channels, Send Messages, Attach Files, Read Message History, Embed
   Links and Manage Channels. Turn **Public Bot** off.
6. Right-click the server, **Copy Server ID** (requires Developer Mode under Advanced settings).
   That is the guild ID the builder wants.

The bot reads its own application owner on first `READY` and accepts commands only from that
account. A second account in the channel is warned once and ignored.
