"""Run the bundled Chinese/English OCR models for one local image."""

import json
import contextlib
import sys
from pathlib import Path

from rapidocr_onnxruntime import RapidOCR


def main():
    request = json.loads(sys.stdin.buffer.readline(32768).decode("utf-8"))
    nonce = request["requestNonce"]
    try:
        image = Path(request["imagePath"])
        with contextlib.redirect_stdout(sys.stderr):
            ocr = RapidOCR(intra_op_num_threads=2, inter_op_num_threads=1,
                           print_verbose=False)
            lines, _ = ocr(image.read_bytes(), use_det=not request.get("singleLine", False),
                           use_cls=not request.get("singleLine", False))
        if request.get("singleLine", False):
            result = [{"text": row[0], "score": float(row[1])} for row in lines or []]
        else:
            result = [{"text": row[1], "score": float(row[2])} for row in lines or []]
        payload = {"requestNonce": nonce, "lines": result}
    except Exception as error:
        print(f"OCR: {type(error).__name__}", file=sys.stderr)
        payload = {"requestNonce": nonce, "error": "识别失败，请检查图片和本地模型。"}
    sys.stdout.buffer.write((json.dumps(payload, ensure_ascii=False) + "\n").encode("utf-8"))


if __name__ == "__main__":
    main()
