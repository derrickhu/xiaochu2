#!/usr/bin/env python3
"""
Batch-generate 13 Chinese voiceover MP3s (10 flagship UR skill battle cries + 3 combo/victory announcer lines)
via Vertex AI Gemini TTS (vertex-media/scripts/generate.py speech) and compress to minigame-ready 24kHz mono MP3.

Usage (once Vertex AI spend cap is raised):
  /usr/bin/python3 tools/generate_ur_voices_vertex.py
"""
import os
import subprocess
import tempfile

OUT_DIR = os.path.join("unity", "Assets", "Resources", "Audio", "subpackages", "pkg-audio", "audio", "voice")
GEN_SCRIPT = os.path.expanduser("~/.cursor/skills/vertex-media/scripts/generate.py")

LINES = [
    ("vo_ur_pet_002", "Kore",   "用清冷凌厉的女剑仙战吼语气简短有力地说：剑光破界，万盾俱碎！"),
    ("vo_ur_pet_006", "Fenrir", "用威严洪亮的冰龙皇语气短促有力地说：玄冰苍岚，冻结万界！"),
    ("vo_ur_pet_008", "Orus",   "用霸气炽烈的魔将战吼语气简短有力地说：焚天业火，轮转不息！"),
    ("vo_ur_pet_013", "Aoede",  "用灵动清脆的仙灵少女语气短促有力地说：雷纹九宫，必中天罚！"),
    ("vo_ur_pet_018", "Zephyr", "用神秘从容的灵狐仙子语气短促有力地说：时空定格，随我布阵！"),
    ("vo_ur_pet_022", "Charon", "用深沉浩瀚的沧海古神语气短促有力地说：归墟六合，沧溟归位！"),
    ("vo_ur_pet_026", "Fenrir", "用狂傲威压的魔尊语气短促有力地说：天魔觉醒，陨星降世！"),
    ("vo_ur_pet_030", "Orus",   "用沉稳厚重的护卫大将语气短促有力地说：裂隙晶壁，万劫不破！"),
    ("vo_ur_pet_058", "Kore",   "用圣洁空灵的神鸟仙音语气短促有力地说：建木通天，万象净化！"),
    ("vo_ur_pet_100", "Charon", "用庄严厚重的大地瑞兽语气短促有力地说：后土双阵，山岳倾天！"),
    ("vo_combo_7",    "Kore",   "用昂扬激燃的竞技场女播报员语气短促有力地喊出：七连神威！"),
    ("vo_combo_10",   "Kore",   "用巅峰沸腾的竞技场女播报员语气极具爆发力地喊出：天元破界！"),
    ("vo_victory_crown", "Kore","用喜悦尊贵的仙宫女司仪语气简短播报：绝巅登顶，威震山海！"),
]


def main():
    os.makedirs(OUT_DIR, exist_ok=True)
    with tempfile.TemporaryDirectory() as tmp:
        for key, voice, prompt in LINES:
            mp3_path = os.path.join(OUT_DIR, f"{key}.mp3")
            if os.path.exists(mp3_path) and os.path.getsize(mp3_path) > 1500:
                print(f"[SKIP] {mp3_path} already exists")
                continue
            wav_path = os.path.join(tmp, f"{key}.wav")
            print(f"[GEN] {key} ({voice}) ...")
            subprocess.run(
                ["/usr/bin/python3", GEN_SCRIPT, "speech",
                 "--prompt", prompt, "--output", wav_path,
                 "--language", "zh-CN", "--voice", voice],
                check=True,
            )
            subprocess.run(
                ["ffmpeg", "-y", "-i", wav_path, "-ac", "1", "-ar", "24000", "-b:a", "32k", mp3_path],
                check=True, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL,
            )
            print(f"[OK] {mp3_path} ({os.path.getsize(mp3_path) // 1024} KB)")


if __name__ == "__main__":
    main()
