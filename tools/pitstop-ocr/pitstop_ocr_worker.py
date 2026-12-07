"""Run the bundled Chinese/English OCR models for one local image."""

import json
import os
import sys
from pathlib import Path


def _write_json(fd, payload):
    data = (json.dumps(payload, ensure_ascii=False) + "\n").encode("utf-8")
    os.write(fd, data)


def main():
    # 在操作系统文件描述符层面保存原始 stdout，将 fd 1 重定向到 stderr，
    # 防止 C++ / ONNXRuntime 底层输出污染主程序解析的 JSON 协议流。
    real_stdout_fd = os.dup(1)
    os.dup2(2, 1)
    nonce = ""
    try:
        raw = sys.stdin.buffer.readline(32768).decode("utf-8")
        request = json.loads(raw)
        nonce = request.get("requestNonce", "")
        from rapidocr_onnxruntime import RapidOCR

        image = Path(request["imagePath"])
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
        print(f"OCR: {type(error).__name__}: {error}", file=sys.stderr, flush=True)
        payload = {"requestNonce": nonce, "error": "识别失败，请检查图片和本地模型。"}
    finally:
        try:
            sys.stdout.flush()
            sys.stderr.flush()
        except Exception:
            pass
    try:
        _write_json(real_stdout_fd, payload)
    finally:
        os.close(real_stdout_fd)


if __name__ == "__main__":
    main()
