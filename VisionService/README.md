# Lab GPU vision service

This service runs Grounding DINO plus SAM 2 locally on the lab GPU. It accepts Quest camera frames over the lab LAN and returns a binary segmentation mask for each target requested by the active Unity task step. It has no hosted model API dependency. Do not expose the port to the public internet.

## Requirements

- Linux lab GPU machine with NVIDIA CUDA, Python 3.10, PyTorch 2.3.1 or newer, and a supported CUDA build.
- The official [IDEA-Research/Grounded-SAM-2](https://github.com/IDEA-Research/Grounded-SAM-2) repository and its two local checkpoints.
- The repository setup builds the Grounding DINO deformable-attention extension. Follow its current installation instructions and model-checkpoint download links; model licenses apply.

From the GPU host:

1. Clone Grounded-SAM-2 beside this `VisionService` folder.
2. Install its SAM 2 and Grounding DINO dependencies as described upstream.
3. Download the SAM 2.1 Hiera Large and Grounding DINO Swin-T checkpoints into their upstream checkpoint folders.
4. Install this service's small web dependencies: `pip install fastapi uvicorn`.
5. Set `GROUNDED_SAM2_ROOT` to the clone path. For a private shared lab network, generate a random value for `SCOOTER_SERVICE_TOKEN` and set it on both the server and Unity build configuration.
6. Start it with `uvicorn server:app --host 0.0.0.0 --port 8768` from this directory. Restrict the host firewall to the lab subnet.
7. Check `http://GPU-LAN-IP:8768/health`; `ready` must be `true` and `device` must be `cuda`.
8. Set `SCOOTER_SAM2_ENDPOINT=https://GPU-LAN-IP:8768/infer` (or an approved private-LAN TLS/reverse-proxy address) before the Unity build. The Quest and GPU must share a reachable network. Plain HTTP is intentionally not enabled in the Android manifest.

## Unity protocol

`POST /infer` receives JSON fields `frameId`, capture time, task/action/phase, JPEG dimensions and base64 bytes, and `targets` containing only the target IDs and text prompts active in the current action. It returns the same `frameId` and a list of `{targetId, score, maskWidth, maskHeight, maskBase64}` records. The mask bytes are row-major, one byte per pixel, 0 for background and nonzero for the segmented target. Response masks can be downsampled but must preserve the source frame aspect ratio.

Unity uses the Quest frame timestamp and camera pose, then maps each returned mask pixel through Quest's camera ray and MRUK environment-depth raycast. Only the observed visible surface is generated; this does not reconstruct occluded/back-side geometry. SAM's generic prompt model cannot guarantee perfect detection of tiny scooter parts, so target prompt tuning and real-device evaluation remain necessary.

## Data handling

Every active camera frame is transmitted to the configured lab GPU host while the task is running. Keep the service on a private approved network, do not log or retain image payloads, and use a firewall plus the bearer token. The Unity app does not upload frames when the endpoint is blank.
