"""Private-LAN SAM 2 segmentation service for Scooter Spatial Handoff.

Grounding DINO (Transformers/Hugging Face implementation) detects only the
active target requested by Unity. SAM 2 segments that box. Frames are processed
locally and are never saved. Keep this service on a trusted private network.
"""
from __future__ import annotations

import base64
import os
from pathlib import Path
from typing import Any, Optional

import cv2
import numpy as np
import torch
from fastapi import FastAPI, Header, HTTPException
from PIL import Image
from pydantic import BaseModel, Field

SAM2_ROOT = Path(os.environ.get("SAM2_ROOT", "../sam2")).resolve()
SAM2_CHECKPOINT = Path(os.environ.get(
    "SAM2_CHECKPOINT", str(SAM2_ROOT / "checkpoints/sam2.1_hiera_large.pt")
))
SAM2_CONFIG = os.environ.get("SAM2_CONFIG", "configs/sam2.1/sam2.1_hiera_l.yaml")
GROUNDING_MODEL_ID = os.environ.get(
    "GROUNDING_MODEL_ID", "IDEA-Research/grounding-dino-tiny"
)
DEVICE = "cuda" if torch.cuda.is_available() else "cpu"
BOX_THRESHOLD = float(os.environ.get("BOX_THRESHOLD", "0.30"))
TEXT_THRESHOLD = float(os.environ.get("TEXT_THRESHOLD", "0.22"))
MASK_MAX_SIDE = int(os.environ.get("MASK_MAX_SIDE", "384"))
REQUIRE_SPATIAL_PROMPT = os.environ.get("REQUIRE_SPATIAL_PROMPT", "true").lower() == "true"
MAX_MASK_AREA_FRACTION = float(os.environ.get("MAX_MASK_AREA_FRACTION", "0.35"))
SERVICE_TOKEN = os.environ.get("SCOOTER_SERVICE_TOKEN", "")
TAILSCALE_ALLOWED_USER = os.environ.get("SCOOTER_ALLOWED_TAILSCALE_USER", "").strip().casefold()

app = FastAPI(title="Scooter Handoff SAM 2", version="1.1")
sam_predictor: Any = None
grounding_model: Any = None
grounding_processor: Any = None
load_error: str | None = None


class TargetPrompt(BaseModel):
    id: str
    label: str
    # Normalized image coordinates, origin at upper-left. Derived from a calibrated
    # researcher-authored SpatialTargetAnchor; never selected by the participant.
    hasPoint: bool = False
    pointX: Optional[float] = Field(default=None, ge=0.0, le=1.0)
    pointY: Optional[float] = Field(default=None, ge=0.0, le=1.0)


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
    global sam_predictor, grounding_model, grounding_processor, load_error
    if sam_predictor is not None:
        return
    try:
        if not SAM2_CHECKPOINT.is_file():
            raise FileNotFoundError(f"SAM 2 checkpoint not found: {SAM2_CHECKPOINT}")
        from sam2.build_sam import build_sam2
        from sam2.sam2_image_predictor import SAM2ImagePredictor
        from transformers import AutoModelForZeroShotObjectDetection, AutoProcessor

        model = build_sam2(SAM2_CONFIG, str(SAM2_CHECKPOINT), device=DEVICE)
        sam_predictor = SAM2ImagePredictor(model)
        if not REQUIRE_SPATIAL_PROMPT:
            grounding_processor = AutoProcessor.from_pretrained(GROUNDING_MODEL_ID)
            grounding_model = AutoModelForZeroShotObjectDetection.from_pretrained(
                GROUNDING_MODEL_ID
            ).to(DEVICE).eval()
        load_error = None
    except Exception as exc:
        load_error = f"{type(exc).__name__}: {exc}"
        raise


@app.on_event("startup")
def startup() -> None:
    try:
        load_models()
    except Exception:
        # Keep /health available to report setup errors clearly.
        pass


@app.get("/health")
def health() -> dict[str, Any]:
    return {
        "ready": sam_predictor is not None and (REQUIRE_SPATIAL_PROMPT or grounding_model is not None),
        "device": DEVICE,
        "cuda": torch.cuda.is_available(),
        "modelsLoaded": sam_predictor is not None and (REQUIRE_SPATIAL_PROMPT or grounding_model is not None),
        "error": load_error,
    }


@app.post("/infer")
def infer(
    request: InferenceRequest,
    authorization: str | None = Header(default=None),
    tailscale_user_login: str | None = Header(default=None, alias="Tailscale-User-Login"),
) -> dict[str, Any]:
    if TAILSCALE_ALLOWED_USER:
        # Authenticate only through trusted Tailscale Serve identity headers.
        # The API must listen on loopback so callers cannot forge this header directly.
        if (tailscale_user_login or "").strip().casefold() != TAILSCALE_ALLOWED_USER:
            raise HTTPException(status_code=401, detail="Caller is not the allowed Tailscale user")
    else:
        if not SERVICE_TOKEN:
            raise HTTPException(status_code=503, detail="No API credential is configured")
        if authorization != f"Bearer {SERVICE_TOKEN}":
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

        rgb = cv2.cvtColor(decoded, cv2.COLOR_BGR2RGB)
        image = Image.fromarray(rgb)
        sam_predictor.set_image(rgb)
        results: list[dict[str, Any]] = []

        for target in request.targets:
            box = None
            base_score = 0.0
            point_coords = None
            point_labels = None
            normalized_point = target.hasPoint and target.pointX is not None and target.pointY is not None

            # Prefer a spatially calibrated prompt point. It is projected from the
            # active target's Unity anchor into this camera frame, so the participant
            # never has to point at or select the object.
            if normalized_point:
                px = min(width - 1, max(0, round(float(target.pointX) * (width - 1))))
                py = min(height - 1, max(0, round(float(target.pointY) * (height - 1))))
                point_coords = np.asarray([[px, py]], dtype=np.float32)
                point_labels = np.asarray([1], dtype=np.int32)
            elif REQUIRE_SPATIAL_PROMPT:
                # Fail closed: generic text prompts alone produced over-large scooter
                # masks in the validation photos, so do not show an ungrounded result.
                continue
            else:
                caption = target.label.strip().lower().rstrip(".") + "."
                inputs = grounding_processor(images=image, text=caption, return_tensors="pt")
                inputs = {key: value.to(DEVICE) if hasattr(value, "to") else value
                          for key, value in inputs.items()}
                with torch.inference_mode():
                    outputs = grounding_model(**inputs)
                    detections = grounding_processor.post_process_grounded_object_detection(
                        outputs,
                        inputs["input_ids"],
                        threshold=BOX_THRESHOLD,
                        text_threshold=TEXT_THRESHOLD,
                        target_sizes=[(height, width)],
                    )[0]
                scores = detections["scores"]
                if scores.numel() == 0:
                    continue
                best_index = int(torch.argmax(scores).item())
                box = detections["boxes"][best_index:best_index + 1].detach().float().cpu().numpy()
                base_score = float(scores[best_index].item())

            with torch.inference_mode():
                if DEVICE == "cuda":
                    with torch.autocast(device_type="cuda", dtype=torch.bfloat16):
                        masks, sam_scores, _ = sam_predictor.predict(
                            point_coords=point_coords, point_labels=point_labels,
                            box=box, multimask_output=normalized_point,
                        )
                else:
                    masks, sam_scores, _ = sam_predictor.predict(
                        point_coords=point_coords, point_labels=point_labels,
                        box=box, multimask_output=normalized_point,
                    )

            candidate_masks = np.asarray(masks).reshape((-1, height, width))
            candidate_scores = np.asarray(sam_scores).reshape(-1)
            chosen = None
            chosen_score = -1.0
            for index, candidate in enumerate(candidate_masks):
                binary = candidate.astype(bool)
                area_fraction = float(binary.mean())
                if area_fraction <= 0.0 or area_fraction > MAX_MASK_AREA_FRACTION:
                    continue
                if normalized_point and not binary[py, px]:
                    continue
                score = float(candidate_scores[index]) if index < len(candidate_scores) else 0.0
                if score > chosen_score:
                    chosen = binary.astype(np.uint8)
                    chosen_score = score
            if chosen is None:
                continue

            mask = chosen
            out_w, out_h = width, height
            scale = min(1.0, MASK_MAX_SIDE / max(width, height))
            if scale < 1.0:
                out_w, out_h = max(2, round(width * scale)), max(2, round(height * scale))
                mask = cv2.resize(mask, (out_w, out_h), interpolation=cv2.INTER_NEAREST)

            results.append({
                "targetId": target.id,
                "score": chosen_score if normalized_point else base_score,
                "maskWidth": out_w,
                "maskHeight": out_h,
                "maskBase64": base64.b64encode((mask * 255).tobytes(order="C")).decode("ascii"),
                "samScore": chosen_score,
            })
        return {"frameId": request.frameId, "targets": results}
    except HTTPException:
        raise
    except Exception as exc:
        raise HTTPException(status_code=500, detail=f"Inference failed: {type(exc).__name__}: {exc}") from exc
