# From Finding to Fitting

Scooter Spatial Handoff is a Unity research app for Meta Quest. It explores who should control changes in augmented reality guidance while a person folds a scooter handlebar or fits a saddle. The app offers computer-controlled and user-controlled guidance.

[Join the Quest test](https://www.meta.com/s/6Ntx56iwY) to install the headset build. The physical tasks use a tagged scooter. See the [marker placement and setup guide](COMPUTER_CONTROL_QR_SETUP.md) and [printable QR sheet](Printables/Scooter_QR_Markers.pdf).

## Build and run

1. Install Unity **6000.3.23f1** with Android Build Support, Android SDK & NDK Tools, and OpenJDK.
2. Open the repository root in Unity Hub and let Unity restore the packages.
3. Choose **Scooter Handoff → Quest → Configure, Build and Deploy**. The command prepares the condition and task menus, regenerates the two study scenes, and writes the Android installer to `Builds/Quest/ScooterHandoffStudy.apk`.
4. Install the APK on a development headset using Meta Quest Developer Hub. Launch the app, grant the requested scene permission, and select a guidance condition and task.

## Project layout

- `Assets/ScooterHandoff/Scripts/` contains the task flow, controller input, QR tracking, and study logging. The computer-controlled flow uses changes in marker pose as evidence of task progress.
- `Assets/ScooterHandoff/TaskData/` contains the folding and saddle task definitions. `Assets/Scenes/` contains the Unity scenes.
- `Assets/ScooterHandoff/Editor/` contains the scene builders, Quest build configuration, and flow check. Run **Scooter Handoff → Run Flow Smoke Check** in Unity to exercise both tasks under both guidance policies.
- `Printables/` contains the marker sheets. `Tools/generate_qr_markers.py` generates the SVG sheet.
- `VisionService/` contains the separate segmentation prototype. The QR-guided Quest build runs independently of that service.

The Quest build uses Android version code **5** and package name `com.saharnaz.scooterhandoffcomputercontrol`.
