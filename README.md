# AirPulse

Check your AirPods and case batteries from the Windows system tray. Hover for a quick look or click for the 3D view.

**[Download AirPulse.exe](https://github.com/bzmind/AirPulse/releases/latest/download/AirPulse.exe)** · [Releases](https://github.com/bzmind/AirPulse/releases)

<p>
  <img src="docs/home.png" alt="AirPulse showing both earbuds and the charging case" height="340">
  <img src="docs/settings.png" alt="Appearance settings for transparency, blur and borders" height="340">
</p>

## My setup for precise battery readings

I used the AirPods Native AAP service. AirPulse reads its events and shows exact percentages when available. Without the service, AirPulse uses Bluetooth LE in 10% steps.

**Requirements** — Windows 11 x64, .NET Framework 4.8+, admin rights for setup, and a compatible USB Bluetooth adapter. Setup changes the adapter driver and may briefly disconnect Bluetooth devices.

1. Pair your AirPods in **Settings → Bluetooth & devices**.
2. Install [usbip-win2 0.9.8.1](https://github.com/vadimgrn/usbip-win2/releases/tag/v.0.9.8.1) using `USBip-0.9.8.1-x64.exe`.
3. Run `AirPods-Setup.exe` from [AirPods Native 0.4.4](https://github.com/Gumko/airpods-native-win/releases/tag/v0.4.4). Rerun it if you installed it before usbip-win2. Restart if prompted.
4. In `services.msc`, check that **AirPods Bluetooth** (`AirPodsHci`) is **Running** and **Automatic**. Connect your AirPods and open **AirPulse.exe**. You can close the AirPods Native widget.

I've only tested **AirPods Pro 3**. Other models are untested. The 3D earbuds and case depict AirPods Pro 3 only.
