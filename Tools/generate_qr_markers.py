#!/usr/bin/env python3
"""Generate a one-page, print-ready SVG sheet of the app's QR marker payloads.

Uses only Python's standard library. QR symbols are Version 2, error correction L,
byte mode, with a four-module quiet border. Keep each payload unique on the scooter.
"""

from html import escape
from pathlib import Path


MARKERS = [
    ("scooter_frame", "Fixed scooter frame", "Reference marker. Keep it still."),
    ("folding_latch", "Folding latch", "Attach to the moving latch lever."),
    ("recessed_release_pin", "Pin area", "Attach beside the silver pin, on fixed housing."),
    ("rounded_tip_pusher", "Rounded-tip pusher", "Attach near the working tip, if possible."),
    ("folding_handlebar", "Folding handlebar", "Attach to the handlebar/stem that folds."),
    ("seat_post_clamp", "Seat-post clamp", "Attach to the clamp lever."),
    ("seat_post", "Seat post", "Attach near the white safety line."),
]

VERSION = 2
SIZE = 17 + 4 * VERSION
DATA_CODEWORDS = 34
ECC_CODEWORDS = 10


def gf_mul(x, y):
    result = 0
    while y:
        if y & 1:
            result ^= x
        y >>= 1
        x <<= 1
        if x & 0x100:
            x ^= 0x11D
    return result


def reed_solomon_remainder(data, degree):
    generator = [1]
    root = 1
    for _ in range(degree):
        product = [0] * (len(generator) + 1)
        for i, coefficient in enumerate(generator):
            product[i] ^= coefficient
            product[i + 1] ^= gf_mul(coefficient, root)
        generator = product
        root = gf_mul(root, 2)

    remainder = list(data) + [0] * degree
    for i in range(len(data)):
        factor = remainder[i]
        if factor:
            for j, coefficient in enumerate(generator):
                remainder[i + j] ^= gf_mul(coefficient, factor)
    return remainder[-degree:]


def append_bits(bits, value, length):
    for shift in range(length - 1, -1, -1):
        bits.append((value >> shift) & 1)


def codewords_for(payload):
    raw = payload.encode("utf-8")
    if len(raw) > 32:
        raise ValueError("Payload is too long for this marker sheet: " + payload)
    bits = []
    append_bits(bits, 0b0100, 4)  # byte mode
    append_bits(bits, len(raw), 8)  # versions 1 through 9 use an 8-bit byte count
    for byte in raw:
        append_bits(bits, byte, 8)
    bits.extend([0] * min(4, DATA_CODEWORDS * 8 - len(bits)))
    while len(bits) % 8:
        bits.append(0)
    data = []
    for start in range(0, len(bits), 8):
        value = 0
        for bit in bits[start:start + 8]:
            value = (value << 1) | bit
        data.append(value)
    pad = (0xEC, 0x11)
    pad_index = 0
    while len(data) < DATA_CODEWORDS:
        data.append(pad[pad_index % 2])
        pad_index += 1
    return data + reed_solomon_remainder(data, ECC_CODEWORDS)


def format_bits(mask):
    data = (0b01 << 3) | mask  # error correction L, then mask identifier
    remainder = data << 10
    generator = 0x537
    while remainder.bit_length() >= generator.bit_length():
        remainder ^= generator << (remainder.bit_length() - generator.bit_length())
    return ((data << 10) | remainder) ^ 0x5412


def qr_matrix(payload):
    modules = [[False] * SIZE for _ in range(SIZE)]
    function = [[False] * SIZE for _ in range(SIZE)]

    def set_function(x, y, dark):
        modules[y][x] = bool(dark)
        function[y][x] = True

    def finder(cx, cy):
        for dy in range(-4, 5):
            for dx in range(-4, 5):
                x, y = cx + dx, cy + dy
                if 0 <= x < SIZE and 0 <= y < SIZE:
                    distance = max(abs(dx), abs(dy))
                    set_function(x, y, distance != 2 and distance != 4)

    finder(3, 3)
    finder(SIZE - 4, 3)
    finder(3, SIZE - 4)

    for i in range(8, SIZE - 8):
        set_function(6, i, i % 2 == 0)
        set_function(i, 6, i % 2 == 0)

    # Version 2 has one 5x5 alignment pattern, centered at (18, 18).
    for dy in range(-2, 3):
        for dx in range(-2, 3):
            set_function(18 + dx, 18 + dy, max(abs(dx), abs(dy)) != 1)

    # Reserve and write both copies of the format information (mask 0).
    format_value = format_bits(0)
    for i in range(6):
        set_function(8, i, (format_value >> i) & 1)
    set_function(8, 7, (format_value >> 6) & 1)
    set_function(8, 8, (format_value >> 7) & 1)
    set_function(7, 8, (format_value >> 8) & 1)
    for i in range(9, 15):
        set_function(14 - i, 8, (format_value >> i) & 1)
    for i in range(8):
        set_function(SIZE - 1 - i, 8, (format_value >> i) & 1)
    for i in range(8, 15):
        set_function(8, SIZE - 15 + i, (format_value >> i) & 1)
    set_function(8, SIZE - 8, True)

    bitstream = []
    for word in codewords_for(payload):
        append_bits(bitstream, word, 8)
    bit_index = 0
    right = SIZE - 1
    upward = True
    while right >= 1:
        if right == 6:
            right -= 1
        for vertical_index in range(SIZE):
            y = SIZE - 1 - vertical_index if upward else vertical_index
            for offset in range(2):
                x = right - offset
                if function[y][x]:
                    continue
                bit = bitstream[bit_index] if bit_index < len(bitstream) else 0
                bit_index += 1
                # Standard QR mask pattern 0: (x + y) is even.
                modules[y][x] = bool(bit ^ (1 if (x + y) % 2 == 0 else 0))
        right -= 2
        upward = not upward
    return modules


def svg_qr(payload, x, y, module_size):
    matrix = qr_matrix(payload)
    quiet = 4
    pieces = []
    for row, values in enumerate(matrix):
        for col, dark in enumerate(values):
            if dark:
                pieces.append(
                    f'<rect x="{x + (col + quiet) * module_size:.2f}" '
                    f'y="{y + (row + quiet) * module_size:.2f}" '
                    f'width="{module_size:.2f}" height="{module_size:.2f}"/>'
                )
    return "\n".join(pieces)


def make_sheet():
    # SVG page is US Letter. Each QR matrix plus quiet zone is about 1.8 inches square.
    page_width, page_height = 612, 792
    cell_width, cell_height = 270, 160
    first_row_top = 690
    qr_side = 126
    module_size = qr_side / (SIZE + 8)
    parts = [
        f'<svg xmlns="http://www.w3.org/2000/svg" width="8.5in" height="11in" viewBox="0 0 {page_width} {page_height}">',
        '<rect width="612" height="792" fill="#fff"/>',
        '<style>text{font-family:Arial,Helvetica,sans-serif;fill:#111}.title{font-size:15px;font-weight:bold}.sub{font-size:9px}.part{font-size:11px;font-weight:bold}.payload{font-size:8px;font-weight:bold}.note{font-size:7px}</style>',
        '<text class="title" x="30" y="31">SCOOTER PART TRACKING — QR MARKERS</text>',
        '<text class="sub" x="30" y="49">Print at 100% / Actual Size. Cut each marker and attach it flat and visibly.</text>',
        '<text class="sub" x="30" y="63">Each payload must appear only once on the scooter at a time. Keep the frame marker fixed.</text>',
        '<text class="sub" x="30" y="77">Keep the sheet and unused/spare codes out of view while using the app.</text>',
    ]
    for index, (payload, part, instruction) in enumerate(MARKERS):
        row, column = divmod(index, 2)
        x = 36 + column * cell_width
        top = first_row_top - row * cell_height
        parts.append(f'<rect x="{x}" y="{792 - top}" width="258" height="152" fill="none" stroke="#aaa" stroke-width="0.6"/>')
        qr_x = x + 7
        qr_y = 792 - top + 12
        parts.append('<g fill="#000">' + svg_qr(payload, qr_x, qr_y, module_size) + '</g>')
        label_x = qr_x + qr_side + 12
        parts.append(f'<text class="part" x="{label_x}" y="{792 - top + 30}">{escape(part)}</text>')
        parts.append(f'<text class="payload" x="{label_x}" y="{792 - top + 48}">{escape(payload)}</text>')
        parts.append(f'<text class="note" x="{label_x}" y="{792 - top + 66}">{escape(instruction)}</text>')
    parts.extend([
        '<text class="note" x="30" y="770">FOLDING TASK: frame · latch · pin area · pusher · handlebar</text>',
        '<text class="note" x="30" y="782">SADDLE TASK: frame · seat-post clamp · seat post</text>',
        '</svg>',
    ])
    return "\n".join(parts)


def pdf_escape(text):
    return text.replace("\\", "\\\\").replace("(", "\\(").replace(")", "\\)")


def pdf_text(text, x, y, size, font="F1"):
    return f"BT /{font} {size} Tf 1 0 0 1 {x} {y} Tm ({pdf_escape(text)}) Tj ET\n"


def make_pdf():
    commands = ["1 1 1 rg 0 0 612 792 re f\n", "0 0 0 rg\n"]
    commands.append(pdf_text("SCOOTER PART TRACKING - QR MARKERS", 30, 759, 16, "F2"))
    commands.append(pdf_text("Print at 100% / Actual Size. Cut each marker and attach it flat and visibly.", 30, 741, 9))
    commands.append(pdf_text("Each payload must appear once on the scooter. Keep the frame marker fixed.", 30, 727, 9))
    commands.append(pdf_text("Keep the sheet and spare codes out of view while using the app.", 30, 713, 9))

    cell_width, cell_height = 258, 150
    left_margin, gap_x = 36, 24
    first_top, row_step = 700, 158
    qr_side = 126
    module_size = qr_side / (SIZE + 8)

    for index, (payload, part, instruction) in enumerate(MARKERS):
        row, column = divmod(index, 2)
        x = left_margin + column * (cell_width + gap_x)
        top = first_top - row * row_step
        y = top - cell_height
        commands.append(f"0.65 G 0.6 w {x} {y} {cell_width} {cell_height} re S\n0 g\n")
        qr_x = x + 7
        qr_y = top - 138
        for matrix_row, values in enumerate(qr_matrix(payload)):
            for matrix_col, dark in enumerate(values):
                if dark:
                    rect_x = qr_x + (matrix_col + 4) * module_size
                    rect_y = qr_y + (SIZE - 1 - matrix_row + 4) * module_size
                    commands.append(f"{rect_x:.3f} {rect_y:.3f} {module_size:.3f} {module_size:.3f} re f\n")
        label_x = qr_x + qr_side + 12
        commands.append(pdf_text(part, label_x, top - 34, 10, "F2"))
        commands.append(pdf_text(payload, label_x, top - 51, 8, "F2"))
        if payload == "recessed_release_pin":
            commands.append(pdf_text("Attach beside the silver pin on", label_x, top - 69, 7))
            commands.append(pdf_text("fixed latch housing.", label_x, top - 80, 7))
        elif payload == "rounded_tip_pusher":
            commands.append(pdf_text("Attach near the working tip.", label_x, top - 69, 7))
        elif payload == "scooter_frame":
            commands.append(pdf_text("Fixed reference; keep still.", label_x, top - 69, 7))
        elif payload == "folding_latch":
            commands.append(pdf_text("Attach to moving latch lever.", label_x, top - 69, 7))
        elif payload == "folding_handlebar":
            commands.append(pdf_text("Attach to the folding stem.", label_x, top - 69, 7))
        elif payload == "seat_post_clamp":
            commands.append(pdf_text("Attach to clamp lever.", label_x, top - 69, 7))
        else:
            commands.append(pdf_text("Attach near the safety line.", label_x, top - 69, 7))

    commands.append(pdf_text("FOLDING TASK: frame - latch - pin area - pusher - handlebar", 30, 30, 8, "F2"))
    commands.append(pdf_text("SADDLE TASK: frame - seat-post clamp - seat post", 30, 17, 8, "F2"))
    stream = "".join(commands).encode("ascii")

    objects = [
        b"<< /Type /Catalog /Pages 2 0 R >>",
        b"<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
        b"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << /Font << /F1 5 0 R /F2 6 0 R >> >> /Contents 4 0 R >>",
        b"<< /Length " + str(len(stream)).encode("ascii") + b" >>\nstream\n" + stream + b"endstream",
        b"<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>",
        b"<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica-Bold >>",
    ]
    output = bytearray(b"%PDF-1.4\n%\xe2\xe3\xcf\xd3\n")
    offsets = [0]
    for number, obj in enumerate(objects, 1):
        offsets.append(len(output))
        output.extend(f"{number} 0 obj\n".encode("ascii"))
        output.extend(obj)
        output.extend(b"\nendobj\n")
    xref_offset = len(output)
    output.extend(f"xref\n0 {len(objects) + 1}\n0000000000 65535 f \n".encode("ascii"))
    for offset in offsets[1:]:
        output.extend(f"{offset:010d} 00000 n \n".encode("ascii"))
    output.extend(f"trailer\n<< /Size {len(objects) + 1} /Root 1 0 R >>\nstartxref\n{xref_offset}\n%%EOF\n".encode("ascii"))
    return bytes(output)


printables = Path(__file__).resolve().parents[1] / "Printables"
printables.mkdir(parents=True, exist_ok=True)
svg_path = printables / "Scooter_QR_Markers.svg"
pdf_path = printables / "Scooter_QR_Markers.pdf"
svg_path.write_text(make_sheet(), encoding="utf-8")
pdf_path.write_bytes(make_pdf())
print(svg_path)
print(pdf_path)
