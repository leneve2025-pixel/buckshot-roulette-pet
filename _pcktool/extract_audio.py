import os, struct, subprocess, sys

EXE_PATH = r"C:\Program Files (x86)\Steam\steamapps\common\Buckshot Roulette\Buckshot Roulette_windows\Buckshot Roulette.exe"
OUT_DIR = os.path.join(os.path.dirname(__file__), "wav_out")
os.makedirs(OUT_DIR, exist_ok=True)

def find_pck_entries(buf):
    idx = 0
    while True:
        i = buf.find(b"GDPC", idx)
        if i < 0:
            raise RuntimeError("No valid GDPC found")
        if i + 20 <= len(buf):
            ver, maj, min_, pat = struct.unpack_from("<4I", buf, i + 4)
            if ver == 2 and maj == 4:
                flags, fbase = struct.unpack_from("<IQ", buf, i + 20)
                p = i + 4 + 16 + 4 + 8 + 16 * 4
                count, = struct.unpack_from("<I", buf, p)
                p += 4
                entries = {}
                for _ in range(count):
                    plen, = struct.unpack_from("<I", buf, p)
                    p += 4
                    pth = buf[p:p+plen].decode("utf-8", "replace").rstrip("\x00")
                    p += plen
                    off, sz = struct.unpack_from("<QQ", buf, p)
                    p += 16 + 16 + 4
                    entries[pth] = (off + fbase, sz)
                return entries
        idx = i + 1

def ogg_crc(page_bytes):
    # Standard Ogg CRC32 (poly 0x04c11db7, no reflection, init 0, xorout 0)
    crc = 0
    for b in page_bytes:
        crc ^= (b << 24)
        for _ in range(8):
            if crc & 0x80000000:
                crc = ((crc << 1) ^ 0x04C11DB7) & 0xFFFFFFFF
            else:
                crc = (crc << 1) & 0xFFFFFFFF
    return crc

def make_ogg_page(packets, granule_pos, seq_no, header_type, serial=0x12345678):
    seg_table = bytearray()
    payload = bytearray()
    for pkt in packets:
        n = len(pkt)
        while n >= 255:
            seg_table.append(255)
            n -= 255
        seg_table.append(n)
        payload.extend(pkt)
    hdr = struct.pack(
        "<4sBBqIIIB",
        b"OggS", 0, header_type, granule_pos, serial, seq_no, 0, len(seg_table)
    )
    page = bytearray(hdr) + seg_table + payload
    crc = ogg_crc(page)
    struct.pack_into("<I", page, 22, crc)
    return bytes(page)

def rsrc_to_ogg(data):
    marker = b"OggPacketSequence\x00"
    pos = data.find(marker)
    if pos < 0:
        raise ValueError("OggPacketSequence not found")
    p = pos + len(marker)
    prop_count, = struct.unpack_from("<I", data, p); p += 4
    pages = []
    granules = []
    for _ in range(prop_count):
        name_idx, vtype = struct.unpack_from("<II", data, p); p += 8
        if vtype == 30:  # ARRAY of ARRAY of PACKED_BYTE_ARRAY
            outer_len, = struct.unpack_from("<I", data, p); p += 4
            for _ in range(outer_len):
                itype, = struct.unpack_from("<I", data, p); p += 4
                assert itype == 30, f"expected 30 got {itype}"
                inner_len, = struct.unpack_from("<I", data, p); p += 4
                pkts = []
                for _ in range(inner_len):
                    ptype, plen = struct.unpack_from("<II", data, p); p += 8
                    assert ptype == 31, f"expected 31 got {ptype}"
                    pkts.append(data[p:p+plen])
                    p += (plen + 3) & ~3
                pages.append(pkts)
        elif vtype in (21, 48):  # PACKED_INT64_ARRAY (granule_positions)
            glen, = struct.unpack_from("<I", data, p); p += 4
            granules = list(struct.unpack_from(f"<{glen}q", data, p))
            p += glen * 8
        elif vtype in (2, 3, 4):  # BOOL / INT / FLOAT
            p += 4
        else:
            break

    out = bytearray()
    for i, pkts in enumerate(pages):
        gp = granules[i] if i < len(granules) else 0
        ht = 0
        if i == 0:
            ht |= 2  # BOS
        if i == len(pages) - 1:
            ht |= 4  # EOS
        out.extend(make_ogg_page(pkts, gp, i, ht))
    return bytes(out)

def main():
    with open(EXE_PATH, "rb") as f:
        buf = f.read()
    entries = find_pck_entries(buf)
    targets = {
        "shot_bang": "mp_gun fire0.ogg",
        "shot_rack": "rack shotgun.ogg",
        "shot_click": "shell latch1.ogg",
        "shot_click2": "gun foley2.ogg",
        "smoke": "player use cigarettes.ogg",
        "magnifier": "dealer use magnifier.ogg",
    }
    for out_name, needle in targets.items():
        match = [k for k in entries if k.startswith("res://.godot/imported/" + needle) and k.endswith(".oggvorbisstr")]
        if not match:
            print("MISSING:", needle)
            continue
        off, sz = entries[match[0]]
        raw = buf[off:off+sz]
        ogg_bytes = rsrc_to_ogg(raw)
        ogg_path = os.path.join(OUT_DIR, out_name + ".ogg")
        wav_path = os.path.join(OUT_DIR, out_name + ".wav")
        with open(ogg_path, "wb") as wf:
            wf.write(ogg_bytes)
        subprocess.run(
            ["ffmpeg", "-y", "-loglevel", "error", "-i", ogg_path, "-ac", "1", "-ar", "22050", "-acodec", "pcm_s16le", wav_path],
            check=True,
        )
        print("OK:", out_name, "->", os.path.getsize(wav_path), "bytes")

if __name__ == "__main__":
    main()
