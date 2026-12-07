"""Plays a map in an exported build and fails unless it works, as on a computer that never had the game before.

    python tools/test_build.py path/to/RhythiaPlus.x86_64 [--slow]

The game runs its own tests (scripts/tests/SmokeTestRunner.cs) with an empty user folder and two generated maps. A test
that is skipped counts as failed: version 1.0.0 exported without errors, but no map started in it.

--slow leaves out the test that needs a normal frame rate, for computers without a graphics card.
"""

import argparse
import io
import json
import math
import os
import pathlib
import struct
import subprocess
import sys
import tempfile
import wave
import zipfile
import zlib

# Parts of the names in SmokeTestRunner.cs
TESTS = [
    "Boot reaches the main menu",
    "Every top bar button opens its menu",
    "Menus keep working after playing a map",
    "background video plays in game",
    "Autoplay run",
    "A perfect run ends with the full score",
    "Rebound pause key pauses the game",
]
NEEDS_FRAME_RATE = ["own video follows the song"]
TIMEOUT = 600


def png(size: int) -> bytes:
    def chunk(name: bytes, data: bytes) -> bytes:
        return struct.pack(">I", len(data)) + name + data + struct.pack(">I", zlib.crc32(name + data))

    pixels = bytes([0] + [64, 128, 192] * size) * size
    header = struct.pack(">IIBBBBB", size, size, 8, 2, 0, 0, 0)
    signature = bytes([137, 80, 78, 71, 13, 10, 26, 10])

    return signature + chunk(b"IHDR", header) + chunk(b"IDAT", zlib.compress(pixels)) + chunk(b"IEND", b"")


def write_map(path: pathlib.Path, title: str, seconds: int, cover: bool) -> None:
    rate = 22050
    audio = io.BytesIO()

    with wave.open(audio, "wb") as song:
        song.setnchannels(1)
        song.setsampwidth(2)
        song.setframerate(rate)
        song.writeframes(b"".join(struct.pack("<h", int(3000 * math.sin(i * 0.1))) for i in range(rate * (seconds + 2))))

    notes = [{"Time": time, "X": i % 3, "Y": i // 3 % 3} for i, time in enumerate(range(2000, seconds * 1000 + 1, 400))]
    data = {
        "Title": f"Build Test - {title}",
        "Mappers": ["Build Test"],
        "Difficulty": 1,
        "CustomDifficultyName": "Easy",
        "AudioFileName": "audio",
        "ImagePath": "cover" if cover else "",
        "Notes": notes,
    }

    with zipfile.ZipFile(path, "w") as file:
        file.writestr("map", json.dumps(data))
        file.writestr("audio", audio.getvalue())

        if cover:
            file.writestr("cover", png(64))


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("game", type=pathlib.Path)
    parser.add_argument("--slow", action="store_true")
    options = parser.parse_args()
    tests = TESTS + ([] if options.slow else NEEDS_FRAME_RATE)

    repository = pathlib.Path(__file__).resolve().parent.parent

    with tempfile.TemporaryDirectory(ignore_cleanup_errors=True) as folder:
        home = pathlib.Path(folder)
        # Where the game keeps its data on Windows, Linux and macOS
        data = home / "Library" / "Application Support" if sys.platform == "darwin" else home / "data"
        maps = data / "RhythiaPlus" / "maps"
        maps.mkdir(parents=True)
        write_map(maps / "build-test-1.rhm", "First", 20, cover=True)
        write_map(maps / "build-test-2.rhm", "Second", 24, cover=False)

        environment = os.environ | {
            "APPDATA": str(data),
            "XDG_DATA_HOME": str(data),
            "RHYTHIA_TEST_DATA": str(repository / "tools" / "test-data"),
        }

        if sys.platform == "darwin":
            environment["HOME"] = str(home)

        try:
            result = subprocess.run(
                [str(options.game.resolve()), "--", "--smoke-test-offline", "--smoke-only=" + "|".join(tests)],
                env=environment,
                stdin=subprocess.DEVNULL,
                stdout=subprocess.PIPE,
                stderr=subprocess.STDOUT,
                timeout=TIMEOUT,
            )
            output, code = result.stdout, result.returncode
        except subprocess.TimeoutExpired as expired:
            output, code = expired.stdout or b"", "none, it was stopped after a timeout"

    lines = output.decode("utf-8", "replace").splitlines()
    print("\n".join(lines))
    print(f"\nExit code: {code}")

    passed = [line for line in lines if "[SMOKE] PASS" in line]
    missing = [test for test in tests if not any(test in line for line in passed)]

    for test in missing:
        print(f"::error::Did not pass in the exported build: {test}")

    if code != 0:
        print(f"::error::The exported build ended with exit code {code}")

    return 1 if missing or code != 0 else 0


if __name__ == "__main__":
    sys.exit(main())
