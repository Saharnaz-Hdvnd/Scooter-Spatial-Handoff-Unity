# Lab GPU SAM 2 vision service

This service accepts current Quest camera frames and only the targets named by the active Unity task step. Unity projects a researcher-calibrated 3D target center into the live Quest camera image; SAM 2 uses that point to segment the target. The service returns a binary 2D mask for Unity to project onto the visible physical surface using Quest camera pose and MRUK environment depth. Frames are decoded in memory and are not written to disk or included in logs.

Keep this endpoint reachable only through private Tailscale Serve. The service validates Tailscale's trusted user identity header; it listens on loopback and must not be exposed directly to the LAN or public internet.

## Supported setup

- Linux x86_64 lab GPU host with an NVIDIA driver and Python 3.12.
- PyTorch and TorchVision installed from matching official CUDA wheels.
- The official [facebookresearch/sam2](https://github.com/facebookresearch/sam2) repository and SAM 2.1 Hiera Large checkpoint.
- Hugging Face [Grounding DINO tiny](https://huggingface.co/IDEA-Research/grounding-dino-tiny), downloaded and cached on first start.

The service uses the Transformers implementation of Grounding DINO, so it does not build the separate Grounding DINO deformable-attention CUDA extension. SAM 2's optional CUDA post-processing extension is disabled; the official SAM 2 code allows inference without that optional mask-cleanup extension.

## Setup on the GPU host

Use a per-user environment; no sudo or system-wide packages are needed. Example:

1. Clone the public SAM 2 source into `~/sam2`.
2. Create a Python 3.12 virtual environment.
3. Install a matching PyTorch/TorchVision pair with the official CUDA wheel index for the host driver.
4. Set `SAM2_BUILD_CUDA=0` and install SAM 2 from `~/sam2`.
5. Install this folder's `requirements.txt`.
6. Download only `sam2.1_hiera_large.pt` into `~/sam2/checkpoints/` using the checkpoint link/script published by the SAM 2 project.
7. Set `SAM2_ROOT` to `~/sam2`, `SCOOTER_ALLOWED_TAILSCALE_USER` to the exact allowed Tailscale login, and `HF_HOME` to a per-user cache path.
8. Start Uvicorn bound to `127.0.0.1:8768` through the lab's `gpu-run`/`tmux` procedure. Publish it only with private Tailscale Serve so the trusted identity header cannot be spoofed from a direct network request.
9. Check `/health`; it must report `ready: true`, `device: cuda`, and `cuda: true`.

In the default calibrated-point mode, only SAM 2 is loaded; no Grounding DINO weights are required. After SAM 2 weights are present, inference needs no model-host internet access. The Quest still needs to join the approved tailnet and have a network route to the GPU host while using remote inference.

## Unity protocol

`POST /infer` receives JSON fields `frameId`, capture time, task/action/phase, JPEG dimensions and base64 bytes, and `targets` containing only target IDs and text labels active in the current action, plus image-projected anchor points. Each target can include `hasPoint`, `pointX`, and `pointY` normalized image coordinates from its calibrated anchor. It returns the same `frameId` and `{targetId, score, maskWidth, maskHeight, maskBase64}` records. The mask is row-major, one byte per pixel (0 background; nonzero target). Returned masks may be downsampled while preserving the source aspect ratio.

Unity uses the Quest frame timestamp and camera pose, then maps each returned mask pixel through the camera ray and MRUK environment-depth raycast. Only the visible observed surface is generated; this does not reconstruct hidden/back-side geometry. SAM 2 is prompt-based, so exact scooter-part detection still requires real-camera validation and careful prompt thresholds. It is not a task-completion detector.

The Unity client expects an HTTPS endpoint. Tailscale Serve terminates HTTPS and forwards trusted identity headers to the loopback service. The Quest must be signed into the allowed tailnet identity; otherwise requests are rejected.

## Data handling

Every active camera frame is transmitted to the configured GPU host while the task is running. The service does not save image payloads and should not be run with request-body logging. Use Tailscale's private HTTPS Serve route and identity check. The Unity client does not upload frames while its endpoint field is blank.
