# Computer-control QR prototype

This is a development copy. The prior project and installed headset version are unchanged.
The prototype uses a separate Android application ID (`com.saharnaz.scooterhandoffcomputercontrol`) so installing it will not replace the existing app.

The computer-controlled condition keeps the virtual scooter stationary. Each task action is shown directly as an instruction. MRUK QR trackables provide the evidence that a physical scooter part moved; when a configured rule is met, `TaskGraphRunner` advances to the next instruction and eventually displays `Task complete.` The user-controlled condition keeps its existing flow.

## QR payloads

Print separate, high-contrast QR codes with these exact text payloads. Each physical code must have a unique payload.

| Payload | Place on |
| --- | --- |
| `scooter_frame` | A fixed, visible part of the scooter frame; reference for the moving tags |
| `folding_latch` | Folding latch lever or its moving housing |
| `rounded_tip_pusher` | The pusher tool, as close to its working tip as practical |
| `recessed_release_pin` | Beside the recessed pin, on a visible surface of the latch assembly |
| `folding_handlebar` | Handlebar/stem assembly that folds |
| `seat_post_clamp` | Seat-post clamp lever |
| `seat_post` | Seat post, near but not covering the safety line |

Use large, plain black-and-white codes, in good light, on surfaces visible from the user’s working position. Do not put a tag where it blocks a warning, hinge, grip, clamp, or moving joint.

For the computer-controlled folding task, the pin and handlebar are one instruction: press the silver recessed pin with the rounded-tip pusher, then fold the handlebar down. The app waits for both the pusher to reach the pin area and the handlebar marker to rotate before advancing. The pin tag identifies the nearby pin area; QR tracking cannot verify the pin’s internal travel, so pusher proximity is a proxy for pressing it.

There are seven unique markers total: five for folding and three for the saddle task, sharing the frame marker. Print the [US Letter marker sheet](Printables/Scooter_QR_Markers.pdf) at 100% / Actual Size (the [SVG version](Printables/Scooter_QR_Markers.svg) is also available). Do not attach multiple visible copies of the same payload: the app requires each tracked payload to be unique. Keep spare prints as replacements only.

## Unity setup

1. Open this development-copy folder in the same Unity Editor version as the original project.
2. Run **Scooter Handoff → Quest → Configure, Build and Deploy**. The setup adds MRUK QR tracking and the QR step-progress component to the two task scenes. The build requests Scene Data permission at runtime; grant it on the headset.
3. Print and attach the unique QR codes above. Start **Handoffs Under Computer Control**, choose a task, and keep the relevant tags visible while performing each action.

The initial thresholds in `QrMarkerStepProgress` are prototype values. QR tracking updates a moving code’s pose less frequently than hand motion and is not frame-perfect, so the part needs to settle and stay visible before an instruction advances. Calibrate the thresholds and test each step on the headset before relying on the completion decisions.
