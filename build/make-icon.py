"""favicon.svg'deki logoyu (mavi yuvarlatılmış kare + üç kitap sırtı) çizip çok boyutlu .ico üretir.
Ek kütüphane gerekmez: PNG elle kodlanır, ICO içine PNG olarak konur (Windows Vista+).
Kullanım: python build/make-icon.py server/src/KitapCell.Desktop/kitapcell.ico
"""
import struct
import sys
import zlib

BG = (0x3D, 0x6A, 0xE0)
FG = (0xFF, 0xFF, 0xFF)


def seg_dist(px, py, ax, ay, bx, by):
    dx, dy = bx - ax, by - ay
    t = max(0.0, min(1.0, ((px - ax) * dx + (py - ay) * dy) / (dx * dx + dy * dy)))
    cx, cy = ax + t * dx, ay + t * dy
    return ((px - cx) ** 2 + (py - cy) ** 2) ** 0.5


def inside_rounded(x, y, size=32.0, r=8.0):
    cx = min(max(x, r), size - r)
    cy = min(max(y, r), size - r)
    return (x - cx) ** 2 + (y - cy) ** 2 <= r * r


SEGMENTS = [(10, 8, 10, 24), (14, 8, 14, 24), (19, 9.5, 23, 23.5)]
HALF_W = 1.3


def render(n, ss=4):
    rows = []
    for j in range(n):
        row = bytearray([0])  # PNG filtre: yok
        for i in range(n):
            bg = fg = 0
            for sj in range(ss):
                for si in range(ss):
                    x = (i + (si + 0.5) / ss) * 32 / n
                    y = (j + (sj + 0.5) / ss) * 32 / n
                    if inside_rounded(x, y):
                        if any(seg_dist(x, y, *s) <= HALF_W for s in SEGMENTS):
                            fg += 1
                        else:
                            bg += 1
            total = ss * ss
            a = (bg + fg) / total
            if a == 0:
                row += bytes((0, 0, 0, 0))
                continue
            f = fg / (bg + fg)
            col = [round(BG[k] * (1 - f) + FG[k] * f) for k in range(3)]
            row += bytes(col + [round(a * 255)])
        rows.append(bytes(row))
    raw = b''.join(rows)

    def chunk(tag, data):
        return struct.pack('>I', len(data)) + tag + data + struct.pack('>I', zlib.crc32(tag + data) & 0xffffffff)

    return (b'\x89PNG\r\n\x1a\n' + chunk(b'IHDR', struct.pack('>IIBBBBB', n, n, 8, 6, 0, 0, 0))
            + chunk(b'IDAT', zlib.compress(raw, 9)) + chunk(b'IEND', b''))


def main(out):
    sizes = [16, 20, 24, 32, 40, 48, 64, 128, 256]
    images = [render(n, 4 if n <= 64 else 2) for n in sizes]
    header = struct.pack('<HHH', 0, 1, len(images))
    offset = 6 + 16 * len(images)
    entries = b''
    for n, img in zip(sizes, images):
        entries += struct.pack('<BBBBHHII', n % 256, n % 256, 0, 0, 1, 32, len(img), offset)
        offset += len(img)
    with open(out, 'wb') as f:
        f.write(header + entries + b''.join(images))


if __name__ == '__main__':
    main(sys.argv[1])
