# AirPulse setup

Pair your AirPods in Windows, then run **AirPulse-Setup.exe**. Approve the administrator prompt if Windows asks. A driver change can briefly disconnect Bluetooth devices, so have a wired input device available if needed. If setup requests a restart, restart Windows before opening AirPulse.

## Automatic startup

Setup checks for a compatible USB Bluetooth adapter and paired AirPods before installing [usbip-win2 0.9.8.1 x64](https://github.com/vadimgrn/usbip-win2/releases/tag/v.0.9.8.1) and the standalone [AirPods Native 0.4.4](https://github.com/Gumko/airpods-native-win/releases/tag/v0.4.4) AAP service. A healthy installation is reused. For a recognized installation, setup can correct startup settings and start a stopped service without replacing the other app's files.

Windows starts the service automatically at boot. AirPulse connects to it whenever you open the app, including while Windows is still starting. **Run at startup** in AirPulse controls only the tray app. No separate widget or manual service launch is required.

Setup checks that the current account can receive a status message, even with the earbuds asleep. After a required reboot, AirPulse connects when the service comes up. For live readings, connect your AirPods. For case readings, open the lid with an earbud inside.

Windows retries transient startup failures twice. After repeated failures, the recovery action attempts to restore native Bluetooth. If the adapter is incompatible, another app removed the service, or setup cannot verify Bluetooth support, check pairing and run setup again. AirPulse never reinstalls drivers on launch or exit.

## Removal

Exit AirPulse from the tray. In **Settings → Apps → Installed apps**, uninstall **AirPulse**. Shared Bluetooth components stay installed. If this package installed **AirPulse Bluetooth**, uninstall that entry separately to restore the adapter. Keep USBip installed until Bluetooth recovery finishes. Remove **USBip** only if no other software needs it.

## Build and test

Use Windows x64, the .NET 10 SDK and Inno Setup 7.1.1. Run `.\build.ps1` followed by `.\installer\build.ps1 -Compiler 'path\to\ISCC.exe' -Service 'path\to\airpods-hci-service.exe' -Usbip 'path\to\USBip-0.9.8.1-x64.exe'`. The service binary comes from the official 0.4.4 installation. The build pins both dependencies by SHA-256 and checks USBip's signature.

Run `.\build.ps1 -Test` and `.\installer\ServiceTests.ps1`. Compile `installer\FlowTests.iss` with ISCC and run `.build\setup\FlowTests.exe /VERYSILENT /NORESTART /LOG=flow.log`. The installer tests simulate service and driver operations. The existing-service path and live AAP readings have been tested on Windows. A first install on a clean machine still needs hardware validation.
