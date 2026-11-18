#!/usr/bin/env python3
"""Minimaler Z-Machine-Disassembler (V5/V6/V7/V8) fuer Skald-Analysen.
Nutzung:
  zdis.py <story> header
  zdis.py <story> find <addr>            # Routinen-Startkandidaten, die <addr> als Instruktionsgrenze enthalten
  zdis.py <story> dis <start> [maxbytes] # Routine ab Byte-Adresse disassemblieren
  zdis.py <story> callers <addr>         # Aufrufer, deren Operand die gepackte Adresse von <addr> ist
"""
import sys, struct

d = open(sys.argv[1], 'rb').read()
ver = d[0]
u16 = lambda a: (d[a] << 8) | d[a + 1]
ro, so = u16(0x28) * 8, u16(0x2A) * 8
def unpack_r(p): return {1: 2, 2: 2, 3: 2, 4: 4, 5: 4, 6: 4 , 7: 4, 8: 8}[ver] * p + (ro if ver in (6, 7) else 0)
def pack_r(a):
    m = {3: 2, 4: 4, 5: 4, 6: 4, 7: 4, 8: 8}[ver]
    a -= ro if ver in (6, 7) else 0
    return a // m if a % m == 0 else None

OP2 = {1:'je',2:'jl',3:'jg',4:'dec_chk',5:'inc_chk',6:'jin',7:'test',8:'or',9:'and',10:'test_attr',11:'set_attr',12:'clear_attr',13:'store',14:'insert_obj',15:'loadw',16:'loadb',17:'get_prop',18:'get_prop_addr',19:'get_next_prop',20:'add',21:'sub',22:'mul',23:'div',24:'mod',25:'call_2s',26:'call_2n',27:'set_colour',28:'throw'}
OP1 = {0:'jz',1:'get_sibling',2:'get_child',3:'get_parent',4:'get_prop_len',5:'inc',6:'dec',7:'print_addr',8:'call_1s',9:'remove_obj',10:'print_obj',11:'ret',12:'jump',13:'print_paddr',14:'load',15:'call_1n'}
OP0 = {0:'rtrue',1:'rfalse',2:'print',3:'print_ret',4:'nop',7:'restart',8:'ret_popped',9:'catch',10:'quit',11:'new_line',12:'show_status',13:'verify',15:'piracy'}
VAR = {0:'call_vs',1:'storew',2:'storeb',3:'put_prop',4:'aread',5:'print_char',6:'print_num',7:'random',8:'push',9:'pull',10:'split_window',11:'set_window',12:'call_vs2',13:'erase_window',14:'erase_line',15:'set_cursor',16:'get_cursor',17:'set_text_style',18:'buffer_mode',19:'output_stream',20:'input_stream',21:'sound_effect',22:'read_char',23:'scan_table',24:'not',25:'call_vn',26:'call_vn2',27:'tokenise',28:'encode_text',29:'copy_table',30:'print_table',31:'check_arg_count'}
EXT = {0:'save',1:'restore',2:'log_shift',3:'art_shift',4:'set_font',5:'draw_picture',6:'picture_data',7:'erase_picture',8:'set_margins',9:'save_undo',10:'restore_undo',11:'print_unicode',12:'check_unicode',13:'set_true_colour',16:'move_window',17:'window_size',18:'window_style',19:'get_wind_prop',20:'scroll_window',21:'pop_stack',22:'read_mouse',23:'mouse_window',24:'push_stack',25:'put_wind_prop',26:'print_form',27:'make_menu',28:'picture_table'}
STORE2 = {8,9,15,16,17,18,19,20,21,22,23,24,25}
STORE1 = {1,2,3,4,8,14}
STOREV = {0,4,7,12,22,23,24}
STOREX = {0,1,2,3,4,9,10,12,19}
BR2 = {1,2,3,4,5,6,7,10}
BR1 = {0,1,2}
BRV = {23,31}
BRX = {6,24,27}
BRX0 = {13, 15}

def var(n):
    return 'sp' if n == 0 else ('L%02d' % (n - 1) if n < 16 else 'G%02X' % (n - 16))

def zstr(a):
    """liefert (text, ende)"""
    out = []; shift = 0; alpha = 0
    A = ['abcdefghijklmnopqrstuvwxyz', 'ABCDEFGHIJKLMNOPQRSTUVWXYZ', ' \n0123456789.,!?_#\'"/\\-:()']
    zc = []
    while True:
        w = u16(a); a += 2
        zc += [(w >> 10) & 31, (w >> 5) & 31, w & 31]
        if w & 0x8000: break
    i = 0; s = ''; cur = 0
    while i < len(zc):
        c = zc[i]; i += 1
        if c == 0: s += ' '
        elif c in (1, 2, 3):
            i += 1  # Abkuerzung (nicht aufgeloest)
            s += '<abbr%d>' % c
        elif c in (4, 5): cur = c - 3 if True else 0
        else:
            if cur == 2 and c == 6:
                if i + 1 < len(zc): s += chr((zc[i] << 5) | zc[i + 1]) if 32 <= ((zc[i] << 5) | zc[i + 1]) < 127 else '?'; i += 2
            else: s += A[cur][c - 6]
            cur = 0
    return s, a

class Bad(Exception): pass

def decode(a):
    st = a
    op = d[a]; a += 1
    ops = []; kind = None; num = None
    if op == 0xBE:
        num = d[a]; a += 1; kind = 'EXT'
        tb = d[a]; a += 1
        types = [(tb >> s) & 3 for s in (6, 4, 2, 0)]
    elif op >= 0xC0:
        num = op & 31; kind = 'VAR' if op & 32 else 'OP2'
        tb = d[a]; a += 1
        types = [(tb >> s) & 3 for s in (6, 4, 2, 0)]
        if kind == 'VAR' and num in (12, 26):
            tb2 = d[a]; a += 1
            types += [(tb2 >> s) & 3 for s in (6, 4, 2, 0)]
    elif op >= 0x80:
        t = (op >> 4) & 3
        if t == 3: kind = 'OP0'; num = op & 15; types = []
        else: kind = 'OP1'; num = op & 15; types = [t]
    else:
        kind = 'OP2'; num = op & 31
        types = [1 if op & 0x40 == 0 else 2, 1 if op & 0x20 == 0 else 2]
        types = [1 if not (op & 0x40) else 2, 1 if not (op & 0x20) else 2]
    for t in types:
        if t == 3: break
        if t == 0: v = u16(a); a += 2; ops.append(('#%04X' % v, v, 'L'))
        elif t == 1: v = d[a]; a += 1; ops.append(('#%02X' % v, v, 'S'))
        else: v = d[a]; a += 1; ops.append((var(v), v, 'V'))
    name = {'OP2': OP2, 'OP1': OP1, 'OP0': OP0, 'VAR': VAR, 'EXT': EXT}[kind].get(num)
    if name is None: raise Bad('opcode %s %d' % (kind, num))
    store = None; br = None; text = None
    hasstore = (kind == 'OP2' and num in STORE2) or (kind == 'OP1' and num in STORE1) or (kind == 'VAR' and num in STOREV) or (kind == 'EXT' and num in STOREX)
    hasbr = (kind == 'OP2' and num in BR2) or (kind == 'OP1' and num in BR1) or (kind == 'OP0' and num in BRX0) or (kind == 'VAR' and num in BRV) or (kind == 'EXT' and num in BRX)
    if kind == 'OP0' and num in (2, 3): text, a = zstr(a)
    if hasstore:
        store = var(d[a]); a += 1
    if hasbr:
        b = d[a]; a += 1
        neg = not (b & 0x80)
        if b & 0x40: off = b & 0x3F
        else:
            off = ((b & 0x3F) << 8) | d[a]; a += 1
            if off & 0x2000: off -= 0x4000
        if off == 0: tgt = 'rfalse'
        elif off == 1: tgt = 'rtrue'
        else: tgt = '%04X' % (a + off - 2)
        br = ('!' if neg else '') + tgt
    if a > len(d): raise Bad('eof')
    return st, a, name, ops, store, br, text, kind, num

def fmt(r):
    st, a, name, ops, store, br, text, kind, num = r
    s = '%04X: %-14s %s' % (st, name, ' '.join(o[0] for o in ops))
    if text is not None: s += ' "%s"' % text.replace('\n', '\\n')
    if store: s += ' -> ' + store
    if br: s += ' ?' + br
    # lesbare Hinweise: call-Ziele
    if kind in ('OP1', 'OP2', 'VAR') and name.startswith('call') and ops and ops[0][2] == 'L':
        s += '   ; Routine @%05X' % unpack_r(ops[0][1])
    return s

def routine_header(a):
    n = d[a]
    if n > 15: raise Bad('locals')
    return n, a + 1 + (2 * n if ver < 5 else 0)

def try_run(start, until=None, maxinstr=4000):
    """linear disassemblieren; True wenn until Instruktionsgrenze trifft."""
    n, a = routine_header(start)
    seen = []
    maxbr = a
    for _ in range(maxinstr):
        r = decode(a); seen.append(r)
        if until is not None and r[0] == until: return seen, True
        if r[0] > (until or 0) and until is not None: return seen, False
        a = r[1]
        if r[2] in ('ret', 'rtrue', 'rfalse', 'print_ret', 'ret_popped', 'quit', 'restart', 'jump', 'throw') and until is None:
            pass
    return seen, False

def dis(start, maxb=0x600):
    n, a = routine_header(start)
    print('Routine @%05X  (packed %04X)  locals=%d' % (start, pack_r(start) or 0, n))
    end = start + maxb
    farthest = a
    while a < end:
        try: r = decode(a)
        except Bad as e: print('%04X: ?? (%s)' % (a, e)); break
        print(fmt(r))
        if r[5] and r[5].lstrip('!') not in ('rfalse', 'rtrue'):
            farthest = max(farthest, int(r[5].lstrip('!'), 16))
        if r[2] == 'jump':
            off = r[3][0][1]
            if off & 0x8000: off -= 0x10000
            tgt = r[1] + off - 2
            if tgt > farthest: farthest = tgt
        a = r[1]
        if r[2] in ('ret', 'rtrue', 'rfalse', 'print_ret', 'ret_popped', 'quit', 'restart', 'jump', 'throw') and a > farthest:
            break

cmd = sys.argv[2]
if cmd == 'header':
    print('version', ver, 'routines_offset %X strings_offset %X' % (ro, so), 'globals %04X' % u16(0x0C), 'static %04X' % u16(0x0E), 'size', len(d))
elif cmd == 'find':
    tgt = int(sys.argv[3], 16)
    cands = []
    for s in range(max(tgt - 0x3000, ro), tgt, 4):
        if s < 0x40 or (s - (ro if ver in (6, 7) else 0)) % 4: continue
        try:
            seen, ok = try_run(s, tgt)
        except Exception: continue
        if ok:
            cands.append(s)
    for s in cands: print('Kandidat Routinenstart %05X (gepackt %04X)' % (s, pack_r(s) or 0))
elif cmd == 'dis':
    dis(int(sys.argv[3], 16), int(sys.argv[4], 16) if len(sys.argv) > 4 else 0x600)
elif cmd == 'callers':
    tgt = int(sys.argv[3], 16); p = pack_r(tgt)
    pat = struct.pack('>H', p)
    i = 0
    while True:
        i = d.find(pat, i)
        if i < 0: break
        print('Treffer Bytes @%05X (Kontext: %s)' % (i, d[max(0, i - 3):i + 4].hex()))
        i += 1

