# AirPulse

Check your AirPods and case batteries from the Windows system tray. Hover for a quick look or click for the 3D view.

**[Download AirPulse Setup](https://github.com/bzmind/AirPulse/releases/latest/download/AirPulse-Setup.exe)**

<p>
  <img src="docs/home.png" alt="AirPulse showing both earbuds and the charging case" height="340">
  <img src="docs/settings.png" alt="Appearance settings for transparency, blur and borders" height="340">
</p>

## Setup

Requires Windows 11 x64, .NET Framework 4.8+, and a compatible USB Bluetooth adapter.

1. Pair your AirPods in Windows and run **AirPulse-Setup.exe**.
2. Approve the administrator prompt if shown. Restart if requested.

AirPulse uses the [AirPods Native](https://github.com/Gumko/airpods-native-win) AAP service for battery readings. Setup includes the service and [usbip-win2](https://github.com/vadimgrn/usbip-win2) without the Native widget. Driver changes can briefly disconnect Bluetooth devices. [Setup details](installer/README.md)

I've only tested **AirPods Pro 3**. Other models are untested. The 3D earbuds and case depict AirPods Pro 3 only.
