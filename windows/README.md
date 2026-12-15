# DeskSwapper for Windows (preview)

The optional Windows tray app returns your desk to the Mac. It supports only the hardware and pairings below. The Mac receives the monitor and Bluetooth devices. No Mac helper is required. The project uses Windows Forms, Windows DDC/CI and HidSharp.

## Build on Windows

Install the .NET 10 SDK with Windows Desktop support and allow NuGet package restore. Open PowerShell in the extracted folder containing DeskSwapper.csproj.

    dotnet restore -r win-x64
    dotnet publish -c Release -r win-x64 --self-contained false --no-restore -o .\publish

Keep the entire publish directory together. The target PC needs the x64 .NET 10 Desktop Runtime. Run `dotnet run --project tests` for seven simulated checks without accessing hardware.

HidSharp 2.6.4 is a separate dependency by James F. Bellinger, licensed under Apache 2.0. The build copies its license into the publish folder.

## Configure locally

No private settings are bundled. The export selects a unique Bluetooth HID++ interface by model and report size. Disconnect duplicate devices of the same model. The host checks require the names stored by the Logitech devices, which may differ from network names. Set these locally in the same PowerShell window before launching.

    $env:DESKSWITCH_WINDOWS_HOST = Read-Host 'Stored Windows name on slot 1'
    $env:DESKSWITCH_MAC_HOST = Read-Host 'Stored Mac name on slot 3'
    $check = Start-Process .\publish\DeskSwapper.exe -ArgumentList '--check' -Wait -PassThru
    Get-Content "$env:LOCALAPPDATA\DeskSwitch\status.txt"
    if ($check.ExitCode -eq 0) { Start-Process .\publish\DeskSwapper.exe }

The check reads hardware without switching. For upgrades, disable Start at sign-in in DeskSwitch and exit it first. DeskSwapper keeps the former settings folder, environment variable names and startup entry. Re-enable startup from the new tray if desired. For Start at sign-in, save both variables under Windows user environment variables and sign in again.

## Use and recovery

Wake the K780 and MX Master 3S on slot 1. Both must already be paired to the Mac on slot 3. The ASUS XG43V must have DDC/CI enabled and be on HDMI 2. Right-click the tray icon to check devices or select the Mac input (DisplayPort by default, HDMI 1 optional). Left-click to switch the display. The app waits for the selected Mac input before sending the keyboard and mouse to slot 3. If DDC/CI stops responding after the display changes, the controls stay on Windows. A Bluetooth write cannot confirm reconnection. To recover, select HDMI 2 manually and return both devices to slot 1.

To remove, turn off Start at sign-in, choose Exit and delete the publish folder. Keep the DeskSwitch settings if you use the old version.

The supervisor restarts the tray after unexpected exits. Choose Exit to stop both processes. Status and lifecycle logs stay under the current user's local application data folder.
