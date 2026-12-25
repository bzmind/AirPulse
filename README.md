# AirPulse

Check your AirPods and case batteries from the Windows system tray. Hover for a quick look or click for the 3D view.

**[Download AirPulse Setup](https://github.com/bzmind/AirPulse/releases/latest/download/AirPulse-Setup.exe)** · [Portable EXE](https://github.com/bzmind/AirPulse/releases/latest/download/AirPulse.exe)

<p>
  <img src="docs/home.png" alt="AirPulse showing both earbuds and the charging case" height="340">
  <img src="docs/settings.png" alt="Appearance settings for transparency, blur and borders" height="340">
</p>

## Setup

Requires Windows 11 x64, .NET Framework 4.8+, and Bluetooth LE.

1. Pair your AirPods in Windows and run **AirPulse-Setup.exe**.
2. For precise percentages, leave **Enable precise battery readings** checked. Approve the administrator prompt and restart if requested. Setup reuses an existing service automatically.

I used the [AirPods Native](https://github.com/Gumko/airpods-native-win) AAP service. Setup includes it and [usbip-win2](https://github.com/vadimgrn/usbip-win2) without the Native widget. AAP requires a compatible USB Bluetooth adapter. Driver changes can briefly disconnect Bluetooth devices. [Setup details and removal](installer/README.md)

I've only tested **AirPods Pro 3**. Other models are untested. The 3D earbuds and case depict AirPods Pro 3 only.
