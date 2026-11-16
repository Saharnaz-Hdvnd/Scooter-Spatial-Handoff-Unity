"""Private LAN inference endpoint for the Scooter Spatial Handoff Unity client.

Models run locally on the lab GPU. Frames are not sent to a hosted API.
Grounding DINO detects only the active step's requested object; SAM 2 segments
the selected detection. See README.md before exposing this service to a network.
"""
from __future__ import annotations

import base64
import os
import tempfile
from pathlib import Path
from typing import Any

import cv2
import numpy as np
import torch
from fastapi import FastAPI, Header, HTTPException
from pydantic import BaseModel, Field

ROOT = Path(os.environ.get("GROUNDED_SAM2_ROOT", "../Grounded-SAM-2")).resolve()
SAM2_CHECKPOINT = os.environ.get("SAM2_CHECKPOINT", str(ROOT / "checkpoints/sam2.1_hiera_large.pt"))
SAM2_CONFIG = os.environ.get("SAM2_CONFIG", "configs/sam2.1/sam2.1_hiera_l.yaml")
DINO_CONFIG = os.environ.get("DINO_CONFIG", "grounding_dino/groundingdino/config/GroundingDINO_SwinT_OGC.py")
DINO_CHECKPOINT = os.environ.get("DINO_CHECKPOINT", str(ROOT / "gdino_checkpoints/groundingdino_swint_ogc.pth"))
DEVICE = "cuda" if torch.cuda.is_available() else "cpu"
BOX_THRESHOLD = float(os.environ.get("BOX_THRESHOLD", "0.30"))
TEXT_THRESHOLD = float(os.environ.get("TEXT_THRESHOLD", "0.22"))
MASK_MAX_SIDE = int(os.environ.get("MASK_MAX_SIDE", "384"))
SERVICE_TOKEN = os.environ.get("SCOOTER_SERVICE_TOKEN", "")

app = FastAPI(title="Scooter Handoff Grounded SAM 2", version="1.0")
sam_predictor: Any = None
grounding_model: Any = None
load_error: str | None = None


class TargetPrompt(BaseModel):
    id: str
    label: str


class InferenceRequest(BaseModel):
    frameId: str
    capturedAtUtc: str = ""
    taskId: str
    actionId: str
    phase: str
    imageWidth: int = Field(gt=1, le=2048)
    imageHeight: int = Field(gt=1, le=2048)
    imageJpegBase64: str
    targets: list[TargetPrompt] = Field(min_length=1, max_length=4)


def load_models() -> None:
    global sam_predictor, grounding_model, load_error
    if sam_predictor is not None:
        return
    try:
        import sys
        sys.path.insert(0, str(ROOT))
        from sam2.build_sam import build_sam2
        from sam2.sam2_image_predictor import SAM2ImagePredictor
        from grounding_dino.groundingdino.util.inference import load_model

        if not Path(SAM2_CHECKPOINT).is_file() or not Path(DINO_CHECKPOINT).is_file():
            raise FileNotFoundError("SAM 2 or Grounding DINO checkpoint is missing")
        sam_model = build_sam2(SAM2_CONFIG, SAM2_CHECKPOINT, device=DEVICE)
        sam_predictor = SAM2ImagePredictor(sam_model)
        grounding_model = load_model(DINO_CONFIG, DINO_CHECKPOINT, device=DEVICE)
        load_error = None
    except Exception as exc:  # surfaced by /health for clear setup diagnostics
        load_error = f"{type(exc).__name__}: {exc}"
        raise


@app.on_event("startup")
def startup() -> None:
    try:
        load_models()
    except Exception:
        # Keep the service available so /health explains exactly what is missing.
        pass


@app.get("/health")
def health() -> dict[str, Any]:
    return {
        "ready": sam_predictor is not None and grounding_model is not None,
        "device": DEVICE,
        "cuda": torch.cuda.is_available(),
        "modelsLoaded": sam_predictor is not None and grounding_model is not None,
        "error": load_error,
    }


@app.post("/infer")
def infer(request: InferenceRequest, authorization: str | None = Header(default=None)) -> dict[str, Any]:
    if SERVICE_TOKEN and authorization != f"Bearer {SERVICE_TOKEN}":
        raise HTTPException(status_code=401, detail="Invalid service token")
    try:
        load_models()
    except Exception as exc:
        raise HTTPException(status_code=503, detail=f"Models are not ready: {exc}") from exc

    try:
        image_bytes = base64.b64decode(request.imageJpegBase64, validate=True)
        decoded = cv2.imdecode(np.frombuffer(image_bytes, dtype=np.uint8), cv2.IMREAD_COLOR)
        if decoded is None:
            raise ValueError("Invalid JPEG frame")
        height, width = decoded.shape[:2]
        if (width, height) != (request.imageWidth, request.imageHeight):
            raise ValueError("Frame dimensions do not match the declared dimensions")

        # Use the upstream repository's own preprocessing to keep DINO's expected tensor format.
        from grounding_dino.groundingdino.util.inference import load_image, predict
        results: list[dict[str, Any]] = []
        with tempfile.NamedTemporaryFile(suffix=".jpg") as frame_file:
            frame_file.write(image_bytes)
            frame_file.flush()
            image_source, image_tensor = load_image(frame_file.name)
            sam_predictor.set_image(image_source)
            for target in request.targets:
                caption = target.label.strip().lower().rstrip(".") + "."
                boxes, box_scores, _ = predict(
                    model=grounding_model,
                    image=image_tensor,
                    caption=caption,
                    box_threshold=BOX_THRESHOLD,
                    text_threshold=TEXT_THRESHOLD,
                    device=DEVICE,
                )
                if len(boxes) == 0:
                    continue
                best_index = int(torch.argmax(box_scores).item())
                box = boxes[best_index:best_index + 1].detach().cpu()
                # Grounding DINO boxes are normalized cxcywh; SAM 2 takes pixel xyxy.
                box_xyxy = box.clone()
                cx, cy, bw, bh = box_xyxy[0].tolist()
                box_xyxy[0] = torch.tensor([
                    (cx - bw / 2) * width,
                    (cy - bh / 2) * height,
                    (cx + bw / 2) * width,
                    (cy + bh / 2) * height,
                ])
                with torch.inference_mode():
                    if DEVICE == "cuda":
                        with torch.autocast(device_type="cuda", dtype=torch.bfloat16):
                            masks, sam_scores, _ = sam_predictor.predict(
                                point_coords=None, point_labels=None,
                                box=box_xyxy.numpy(), multimask_output=False,
                            )
                    else:
                        masks, sam_scores, _ = sam_predictor.predict(
                            point_coords=None, point_labels=None,
                            box=box_xyxy.numpy(), multimask_output=False,
                        )
                mask = np.asarray(masks[0]).squeeze().astype(np.uint8)
                if mask.ndim != 2:
                    continue
                out_w, out_h = width, height
                scale = min(1.0, MASK_MAX_SIDE / max(width, height))
                if scale < 1.0:
                    out_w, out_h = max(2, round(width * scale)), max(2, round(height * scale))
                    mask = cv2.resize(mask, (out_w, out_h), interpolation=cv2.INTER_NEAREST)
                results.append({
                    "targetId": target.id,
                    "score": float(box_scores[best_index].item()),
                    "maskWidth": out_w,
                    "maskHeight": out_h,
                    "maskBase64": base64.b64encode((mask * 255).tobytes(order="C")).decode("ascii"),
                    "samScore": float(np.asarray(sam_scores).reshape(-1)[0]),
                })
        return {"frameId": request.frameId, "targets": results}
    except HTTPException:
        raise
    except Exception as exc:
        raise HTTPException(status_code=500, detail=f"Inference failed: {type(exc).__name__}: {exc}") from exc
