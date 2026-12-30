# TBH Auto — Community Edition (`v1.0.0`)

**Author / Tác giả:** **HairNhor (NHH)** — [github.com/HairNhor/TBHAuto](https://github.com/HairNhor/TBHAuto)  
**VirusTotal (`v1.0.0`):** `0/67 Clean` — [View Scan Report](https://www.virustotal.com/gui/file/ba1757d45ca1ee46b5766366554c88eec6764488f41fb92edd800fa8994b2894)

A clean, open-source **Quality-of-Life (QoL)** automation companion for **Taskbar Hero** (Windows Steam, tested on `v1.4.4`).  
*Công cụ tự động hóa tiện ích (QoL) mã nguồn mở, sạch & an toàn cho **Taskbar Hero** trên Windows Steam.*

---

## ✨ Features / Tính năng chính

- **🌐 Bilingual UI (`English` / `Tiếng Việt`)**: Instant 1-click language switch in the top header.
- **1. Auto Open Stage Chests / Tự động mở rương**: Opens Normal, Boss, and Plague chests at the start of each cycle.
- **2. Smart Corrosion Filter / Bộ lọc Ăn Mòn chi tiết**: Set separate max grade thresholds (`Off` or `0–9`) for **Decoration**, **Engraving**, **Crafting**, and **Equipment** *(locked items & Relics are always protected; Equipment defaults to Off)*.
- **3. Equipment-Only Cube Synthesis / Chỉ Tổng hợp Trang bị**: Locks Cube to Gear synthesis with configurable max grade and full-9-slot repeat.
- **4. Stash & Material Stash Organizer / Phân loại Kho đồ & Kho Nguyên Liệu**: Route high-tier Gear, Reliquaries, and Relics to `Tab 1–7` (or `Don't stash`), plus 6 individual toggles for Material Stash (Offering items, Decoration, Engraving, Crafting, Inscription Scrolls, Soulstones).
- **🔒 Verified Auto-Updater (SHA-256)**: Checks GitHub Releases via HTTPS allowlist (`github.com` / `objects.githubusercontent.com`) and verifies `SHA256SUMS.txt` before applying any update.

---

## 🛡️ Security & Transparency / Bảo mật & Minh bạch

- **100% QoL Only**: No God Mode, no One-Hit Kill, no Speedhack, no stat/level editing, no save tampering, and no online/market interference.
- **Zero Telemetry**: Never collects user data, never reads Steam credentials, and never uploads files. The only network call is checking `api.github.com` for releases (can be disabled in Settings).
- **Windows SmartScreen Note**: Because `TBHAuto.exe` is an open-source community release without a paid EV Code Signing certificate, Windows SmartScreen may show *"Unknown publisher"*. Always verify the file's SHA-256 hash against `SHA256SUMS.txt` on the official GitHub Releases page, or compile directly from this repository.

---

## 🚀 Quick Start / Hướng dẫn nhanh

1. Download **`TBHAuto.exe`** from the latest **GitHub Release** (and optionally verify its hash with `SHA256SUMS.txt`).
2. Run **`TBHAuto.exe`** → it auto-detects your Steam **Taskbar Hero** folder.
3. Click **Install Mod (1-Click)** → click **Launch Game**.
4. In-game hotkeys: **`F7`** (Run 1 cycle), **`F8`** (Toggle Auto), **`F9`** (Trigger Cube), **`F10`** (Dump Status).

---

## ⚠️ Disclaimer & Copyright / Bản quyền & Miễn trừ trách nhiệm

- **Copyright © 2026 HairNhor (NHH)**. Released under the [MIT License](LICENSE).
- If you redistribute or fork this project, please retain attribution to **HairNhor** ([github.com/HairNhor/TBHAuto](https://github.com/HairNhor/TBHAuto)).
- This project is an independent, non-commercial community QoL utility and is not affiliated with or endorsed by the developers of *Taskbar Hero*. See [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md) for BepInEx & Doorstop attributions.
