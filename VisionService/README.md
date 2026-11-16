# Lab GPU SAM 2 vision service

This service accepts current Quest camera frames and only the target(s) named by the active Unity task step. Hugging Face Transformers Grounding DINO proposes a box; Meta SAM 2 segments that box. The service returns a binary image mask for Unity to project into Quest environment depth. Frames are decoded in memory and are not written to disk or included in logs.

Keep this endpoint on a trusted private lab network. Do not expose it to the public internet. The service requires a bearer token.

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
7. Set `SAM2_ROOT` to `~/sam2`, `SCOOTER_SERVICE_TOKEN` to a strong random value, and `HF_HOME` to a per-user cache path.
8. Start the app from this folder with Uvicorn on port 8768. Restrict host firewall access to the approved lab subnet.
9. Check `/health`; it must report `ready: true`, `device: cuda`, and `cuda: true`.

The first start needs internet access to download Grounding DINO and its tokenizer. Once the weights are cached, model inference itself does not need model-host access to the internet. The Quest still needs a network route to the GPU host while using remote inference.

## Unity protocol

`POST /infer` receives JSON fields `frameId`, capture time, task/action/phase, JPEG dimensions and base64 bytes, and `targets` containing only target IDs and text prompts active in the current action. It returns the same `frameId` and `{targetId, score, maskWidth, maskHeight, maskBase64}` records. The mask is row-major, one byte per pixel (0 background; nonzero target). Returned masks may be downsampled while preserving the source aspect ratio.

Unity uses the Quest frame timestamp and camera pose, then maps each returned mask pixel through the camera ray and MRUK environment-depth raycast. Only the visible observed surface is generated; this does not reconstruct hidden/back-side geometry. SAM 2 is prompt-based, so exact scooter-part detection still requires real-camera validation and careful prompt thresholds. It is not a task-completion detector.

The Unity client expects an HTTPS endpoint and the same bearer token. Do not put the server token in this repository or a public build. A trusted HTTPS route/certificate and a network path from the Quest to the GPU host must be configured before connecting the headset.

## Data handling

Every active camera frame is transmitted to the configured GPU host while the task is running. The service does not save image payloads and should not be run with request-body logging. Use the token and a firewall restricted to the lab subnet. The Unity client does not upload frames while its endpoint field is blank.
