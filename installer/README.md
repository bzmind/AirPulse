# AirPulse installer

**AirPulse-Setup.exe** installs AirPulse for the current Windows user and adds a Start menu shortcut. AAP is required for battery readings. Proximity events help animate the case and earbuds. If the service disconnects, live readings stop. The main window labels previous AAP values as cached.

## Precise readings

Pair your earbuds first. Use a wired input device if you rely on a Bluetooth keyboard or mouse. Create a restore point before installing USBip. Setup may temporarily interrupt Bluetooth while the service switches the USB adapter to WinUSB.

- With no existing service, setup launches an elevated installer for **AirPulse Bluetooth**. It checks adapter compatibility before installing [usbip-win2 0.9.8.1 x64](https://github.com/vadimgrn/usbip-win2/releases/tag/v.0.9.8.1) and registering the standalone [AirPods Native 0.4.4](https://github.com/Gumko/airpods-native-win/releases/tag/v0.4.4) service. The Native GUI is excluded. If USBip requests a restart, the service is configured to start on the next boot. Setup never restarts Windows automatically.
- If **AirPodsHci** already exists, setup leaves it and its drivers alone. In `services.msc`, check that **AirPods Bluetooth** is running and set to Automatic. A running service alone does not guarantee a live AAP connection. If the existing service belongs to AirPods Native, removing that app may remove the service too. Rerun AirPulse Setup afterward.
- Setup stops if the Bluetooth components cannot be installed or verified. If an existing service is stopped, start it before retrying. A missing case reading generally requires opening the lid with a bud inside.

## Removal

Exit AirPulse from the tray. In Windows **Settings → Apps → Installed apps**, uninstall **AirPulse**. This leaves shared Bluetooth components intact. If installed by this package, uninstall **AirPulse Bluetooth** separately to stop its service and restore the adapter. Keep USBip installed until Bluetooth recovery is complete. Remove **USBip** only if no other software needs it. Never manually delete the driver backup.

## Build and test

On Windows x64, use the .NET 10 SDK and Inno Setup 7.1.1. From the project root, run `.\build.ps1`, then `.\installer\build.ps1 -Compiler 'path\to\ISCC.exe' -Service 'path\to\airpods-hci-service.exe' -Usbip 'path\to\USBip-0.9.8.1-x64.exe'`. The service binary comes from the official 0.4.4 installation. The build pins both dependencies by SHA-256 and checks USBip's signature.

Compile `installer\FlowTests.iss` with ISCC and run `.build\setup\FlowTests.exe /VERYSILENT /NORESTART /LOG=flow.log`. These ten tests run the same decision logic with simulated adapter, driver and service operations. They do not install drivers. The existing-service path and real AAP battery events were tested on Windows. The clean-machine driver path still needs hardware validation.
