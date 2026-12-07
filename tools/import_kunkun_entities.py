#!/usr/bin/env python3
"""从 kunkunxunqin 提取高清手绘人物、宠物与怪物原图到 art-src/kunkun-entities/。
用法：python tools/import_kunkun_entities.py [--src E:\\kunkunxunqin]
"""
import argparse
import glob
import json
import os
import struct
import subprocess
import tempfile
from collections import deque

import numpy as np
from PIL import Image

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUT_DIR = os.path.join(ROOT, 'art-src', 'kunkun-entities')
UNRES_JS = os.path.join(ROOT, 'tools', 'unres.js')

# 归秦角色键 -> kunkunxunqin client/assets/js 相对目录
ROLE_MAP = {
    'novice_m': 'initial_hd_v1/1_0',
    'novice_f': 'initial_hd_v1/1_1',
    'dao_nv': 'daojia_nv_v2',
    'dao_nan_qm': 'daojia_nan_hd_v1/11',
    'dao_nan_ty': 'daojia_nan_hd_v1/12',
    'mo_ms_m': 'mojia_hd_v1/21_0',
    'mo_ms': 'mojia_hd_v1/21_1',
    'mo_dz_m': 'mojia_hd_v1/22_0',
    'mo_dz': 'mojia_hd_v1/22_1',
    'mo_dj_m': 'mojia_hd_v1/23_0',
    'mo_dj': 'mojia_hd_v1/23_1',
    'yy_f': 'yinyang_hd_v1/31_1',
    'yy_m': 'yinyang_hd_v1/32_0',
}

# 需要导入的生物（宠物 + 怪物）ID 列表
CREATURE_IDS = [
    # 宠物与玄晶天狐
    'bs20', 'ty31', '1014', '30010', '60007',
    '60013', '60012', '60002', 'xz10', 'xz03',
    # 常规/主线/副本/玄兵塔怪物
    'xz07', '70003', '20004', '70006', '50002',
    'npc_zhw', '16069', '1214', '30009', '16067',
    '16076', '20002', '16066', '20003', '16080',
    '40010', '100004', '60009', '30005', '60010',
    '50008', 'bs02', 'bs03', 'bs05',
    '18833', '18835', '18836', '18837', '18838',
    'bs04', 'bs10', 'xz01', 'xz04', '35932', 'xz15', 'ty27',
]


def strip_foot_shadow(im: Image.Image) -> Image.Image:
    """清除人物脚底自带的块状/半透明灰像素阴影（仅在底部 22% 高度范围内做边缘洪水填充）。"""
    im = im.convert('RGBA')
    arr = np.array(im)
    h, w, _ = arr.shape
    y_start = max(0, int(h * 0.78))

    r = arr[:, :, 0].astype(np.int16)
    g = arr[:, :, 1].astype(np.int16)
    b = arr[:, :, 2].astype(np.int16)
    a = arr[:, :, 3].astype(np.int16)

    cmax = np.maximum(np.maximum(r, g), b)
    cmin = np.minimum(np.minimum(r, g), b)
    diff = cmax - cmin
    mean = (r + g + b) / 3.0

    # 两类脚影判定：1) 中性灰实色块；2) 底部半透明灰雾
    cond_solid = (a > 0) & (diff <= 12) & (mean >= 48) & (mean <= 96)
    cond_mist = (a > 0) & (a <= 190) & (cmax < 140) & (diff <= 26)
    shadow_cand = np.zeros((h, w), dtype=bool)
    shadow_cand[y_start:, :] = (cond_solid | cond_mist)[y_start:, :]

    if not shadow_cand.any():
        return im

    visited = np.zeros((h, w), dtype=bool)
    q = deque()

    # 种子：底部 22% 区域内紧挨透明像素（或底边/左右边界）的阴影候选像素
    for y in range(y_start, h):
        for x in range(w):
            if not shadow_cand[y, x]:
                continue
            if y == h - 1 or x == 0 or x == w - 1:
                visited[y, x] = True
                q.append((y, x))
                continue
            if a[y + 1, x] <= 10 or a[y - 1, x] <= 10 or a[y, x - 1] <= 10 or a[y, x + 1] <= 10:
                visited[y, x] = True
                q.append((y, x))

    while q:
        cy, cx = q.popleft()
        for ny, nx in ((cy - 1, cx), (cy + 1, cx), (cy, cx - 1), (cy, cx + 1)):
            if y_start <= ny < h and 0 <= nx < w and not visited[ny, nx] and shadow_cand[ny, nx]:
                visited[ny, nx] = True
                q.append((ny, nx))

    arr[visited, 3] = 0
    # 清除底部 15% 区域里残留的孤立小杂点（像素连通块 <= 10 个像素）
    y_bot = max(0, int(h * 0.85))
    fg = arr[:, :, 3] > 15
    seen_tiny = np.zeros((h, w), dtype=bool)
    for y in range(y_bot, h):
        for x in range(w):
            if not fg[y, x] or seen_tiny[y, x]:
                continue
            comp = []
            tq = deque([(y, x)])
            seen_tiny[y, x] = True
            while tq:
                cy, cx = tq.popleft()
                comp.append((cy, cx))
                if len(comp) > 15:
                    break
                for ny in range(max(0, cy - 1), min(h, cy + 2)):
                    for nx in range(max(0, cx - 1), min(w, cx + 2)):
                        if fg[ny, nx] and not seen_tiny[ny, nx]:
                            seen_tiny[ny, nx] = True
                            tq.append((ny, nx))
            if len(comp) <= 10 and all(py >= y_bot for py, _ in comp):
                for py, px in comp:
                    arr[py, px, 3] = 0
    return Image.fromarray(arr, 'RGBA')


def sample_frames(frames: list, target_n: int) -> list:
    """从帧列表中均匀抽取指定数量的帧。"""
    if len(frames) == target_n:
        return frames
    if len(frames) < target_n:
        out = list(frames)
        while len(out) < target_n:
            out.append(frames[-1])
        return out
    idxs = [round(i * (len(frames) - 1) / (target_n - 1)) for i in range(target_n)]
    return [frames[i] for i in idxs]


def place_on_canvas(role_dir: str, frame: dict, canvas_size=(1000, 600)) -> Image.Image:
    """将单帧按 manifest 的 region 贴回 1000x600 虚拟画布并清洗脚影。"""
    fp = os.path.join(role_dir, frame['path'])
    im = strip_foot_shadow(Image.open(fp))
    rx, ry, rw, rh = [int(round(v)) for v in frame['region']]
    if im.size != (rw, rh):
        im = im.resize((rw, rh), Image.LANCZOS)
    cv = Image.new('RGBA', canvas_size, (0, 0, 0, 0))
    cv.alpha_composite(im, (rx, ry))
    return cv


def build_strip(canvases: list, anchor_x: float = 500.0) -> Image.Image:
    """将若干虚拟画布紧裁剪后按 anchor_x 居中、脚底对齐拼成等宽横向精灵表。"""
    crops = []
    for cv in canvases:
        bb = cv.getchannel('A').point(lambda v: 255 if v > 15 else 0).getbbox()
        if not bb:
            crops.append((Image.new('RGBA', (10, 10), (0, 0, 0, 0)), 5.0, 10))
            continue
        x0, y0, x1, y1 = bb
        c = cv.crop(bb)
        crops.append((c, anchor_x - x0, y1))

    # 统一按所有帧最大左/右半宽和最大高度建格，并让全部帧底部对齐到最靠下的脚底
    left_pad = int(max(ax for _, ax, _ in crops)) + 4
    right_pad = int(max(c.width - ax for c, ax, _ in crops)) + 4
    cw = left_pad + right_pad
    max_h = max(c.height for c, _, _ in crops) + 4
    sheet = Image.new('RGBA', (cw * len(crops), max_h), (0, 0, 0, 0))
    for i, (c, ax, _) in enumerate(crops):
        dx = i * cw + int(round(left_pad - ax))
        dy = max_h - c.height
        sheet.alpha_composite(c, (dx, dy))
    return sheet


def crop_alpha(im: Image.Image, thresh: int = 15) -> Image.Image:
    im = im.convert('RGBA')
    bb = im.getchannel('A').point(lambda v: 255 if v > thresh else 0).getbbox()
    return im.crop(bb) if bb else im


def import_roles(src_root: str):
    roles_out = os.path.join(OUT_DIR, 'roles')
    os.makedirs(roles_out, exist_ok=True)
    js_root = os.path.join(src_root, 'client', 'assets', 'js')

    for key, rel in ROLE_MAP.items():
        rdir = os.path.join(js_root, rel.replace('/', os.sep))
        mf = os.path.join(rdir, 'manifest.json')
        assert os.path.exists(mf), f'缺少人物 manifest: {mf}'
        d = json.load(open(mf, encoding='utf-8'))
        cg = d['cg']
        zd = d['zd']

        out = os.path.join(roles_out, key)
        os.makedirs(out, exist_ok=True)

        # 行走：4 行走帧 + 1 待机帧（walkf 朝右，walkb 朝左）
        wf_frames = sample_frames(cg['right_walk']['frames'], 4) + [cg['right_idle']['frames'][0]]
        wb_frames = sample_frames(cg['left_walk']['frames'], 4) + [cg['left_idle']['frames'][0]]
        build_strip([place_on_canvas(rdir, f) for f in wf_frames]).save(os.path.join(out, 'walkf.png'))
        build_strip([place_on_canvas(rdir, f) for f in wb_frames]).save(os.path.join(out, 'walkb.png'))

        # 战斗待机图（朝左）与立绘
        battle_cv = place_on_canvas(rdir, zd['fight_idle']['frames'][0])
        battle_crop = crop_alpha(battle_cv)
        battle_crop.save(os.path.join(out, 'battle.png'))
        battle_crop.save(os.path.join(out, 'portrait.png'))

        # 施法/攻击 4 帧（atk1 + atk2 均匀抽 4 帧）
        atk_frames = sample_frames(zd['atk1']['frames'] + zd['atk2']['frames'], 4)
        build_strip([place_on_canvas(rdir, f) for f in atk_frames]).save(os.path.join(out, 'cast.png'))

        # 头像：优先找目录内 head.png / head-normal.png；没有则从 battle.png 顶部裁出正方形
        head_src = None
        for cand in ('head.png', 'head-normal.png'):
            hp = os.path.join(rdir, cand)
            if os.path.exists(hp):
                head_src = hp
                break
        if head_src:
            Image.open(head_src).convert('RGBA').resize((160, 160), Image.LANCZOS).save(os.path.join(out, 'head.png'))
        else:
            w, h = battle_crop.size
            sz = int(min(w, h * 0.48))
            lx = max(0, (w - sz) // 2)
            hd = battle_crop.crop((lx, 0, lx + sz, sz))
            sq = Image.new('RGBA', (sz, sz), (43, 36, 64, 255))
            sq.alpha_composite(hd)
            sq.resize((160, 160), Image.LANCZOS).save(os.path.join(out, 'head.png'))

        # 阴阳家高清立绘：从四宫格高清待机原画裁取左上象限并边缘洪水去底
        if key in ('yy_f', 'yy_m'):
            hd_cfg = {
                'yy_f': ('art-preview/yinyang-animation-20261016/generated/female-cross-battle_idle-001.png', 'white'),
                'yy_m': ('art-preview/yinyang-animation-20261016/generated/male-crescent-battle_idle.png', 'magenta'),
            }[key]
            hd_path = os.path.join(src_root, hd_cfg[0].replace('/', os.sep))
            if os.path.exists(hd_path):
                hd_im = key_quadrant_bg(Image.open(hd_path), hd_cfg[1])
                hd_im.save(os.path.join(out, 'portrait_hd.png'))

        print(f'[人物] {key:12s} <- {rel} (battle={battle_crop.size})')


def key_quadrant_bg(im: Image.Image, mode: str) -> Image.Image:
    """裁取 2x2 图集左上格：纯白底用边界洪水填充保护人物高光，洋红抠像底全局剔除并清理 1px 紫边。"""
    im = im.convert('RGBA')
    q = im.crop((0, 0, im.width // 2, im.height // 2))
    arr = np.array(q)
    h, w, _ = arr.shape
    r, g, b, a = arr[:, :, 0].astype(np.int16), arr[:, :, 1].astype(np.int16), arr[:, :, 2].astype(np.int16), arr[:, :, 3]
    if mode == 'magenta':
        visited = (r > 180) & (b > 170) & (g < 120)
        arr[visited, 3] = 0
        fringe = (~visited) & (r > 130) & (b > 120) & (g < 130) & (
            np.roll(visited, 1, 0) | np.roll(visited, -1, 0) | np.roll(visited, 1, 1) | np.roll(visited, -1, 1)
        )
        arr[fringe, 3] = 0
        return crop_alpha(Image.fromarray(arr, 'RGBA'))
    bg_mask = (r > 238) & (g > 238) & (b > 238)
    visited = np.zeros((h, w), dtype=bool)
    dq = deque()
    for x in range(w):
        for y in (0, h - 1):
            if bg_mask[y, x] and not visited[y, x]:
                visited[y, x] = True; dq.append((y, x))
    for y in range(h):
        for x in (0, w - 1):
            if bg_mask[y, x] and not visited[y, x]:
                visited[y, x] = True; dq.append((y, x))
    while dq:
        cy, cx = dq.popleft()
        for ny, nx in ((cy - 1, cx), (cy + 1, cx), (cy, cx - 1), (cy, cx + 1)):
            if 0 <= ny < h and 0 <= nx < w and not visited[ny, nx] and bg_mask[ny, nx]:
                visited[ny, nx] = True
                dq.append((ny, nx))
    arr[visited, 3] = 0
    return crop_alpha(Image.fromarray(arr, 'RGBA'))


def import_sect_npcs(src_root: str):
    """导入阴阳家幽冥/罗刹堂主高清 NPC（纠正原仓库 luosha_NPC 与 youming_NPC 命名交叉）。"""
    npc_out = os.path.join(OUT_DIR, 'npcs')
    os.makedirs(npc_out, exist_ok=True)
    mapping = {
        'yy_youming': 'art-preview/npc-handpaint-20261004/processed/luosha_NPC/frame-000.png',
        'yy_luosha': 'art-preview/npc-handpaint-20261004/processed/youming_NPC/frame-000.png',
    }
    for name, rel in mapping.items():
        fp = os.path.join(src_root, rel.replace('/', os.sep))
        if not os.path.exists(fp):
            continue
        im = crop_alpha(strip_foot_shadow(Image.open(fp)))
        im.save(os.path.join(npc_out, f'{name}.png'))
        print(f'[堂主NPC] {name:12s} <- {rel} ({im.size})')


def read_godot_res(res_path: str) -> Image.Image:
    """通过 tools/unres.js 解包 Godot3 RSCC+zstd ImageTexture 为 RGBA Image。"""
    with tempfile.NamedTemporaryFile(suffix='.rsrc', delete=False) as tf:
        tmp_path = tf.name
    try:
        subprocess.run(['node', UNRES_JS, res_path, tmp_path], check=True, stdout=subprocess.DEVNULL)
        with open(tmp_path, 'rb') as f:
            d = f.read()
    finally:
        if os.path.exists(tmp_path):
            os.remove(tmp_path)

    w = struct.unpack('<I', d[d.find(b'width\0') + 10:][:4])[0]
    h = struct.unpack('<I', d[d.find(b'height\0') + 11:][:4])[0]
    k = d.find(b'data\0\x1f\0\0\0', d.find(b'mipmaps'))
    n = struct.unpack('<I', d[k + 9:k + 13])[0]
    raw = d[k + 13:k + 13 + n]
    assert n == w * h * 4, (res_path, w, h, n)
    return Image.frombytes('RGBA', (w, h), raw)


def import_creatures(src_root: str):
    out_dir = os.path.join(OUT_DIR, 'creatures')
    os.makedirs(out_dir, exist_ok=True)
    prod_root = os.path.join(src_root, 'tmp', 'creature-hd-20261005', 'production')
    ph_root = os.path.join(src_root, 'client', 'assets', 'pet_handpainted')

    gidx_path = os.path.join(src_root, 'art-preview', 'creatures-handpainted-20261005', 'gallery-index.json')
    gidx = {}
    if os.path.exists(gidx_path):
        for row in json.load(open(gidx_path, encoding='utf-8')):
            p = row.get('source', '').replace('C:/Users/ning/Desktop/kunkunxunqin', src_root)
            gidx[row['id']] = p

    for cid in CREATURE_IDS:
        im = None
        src_desc = ''
        p1 = os.path.join(prod_root, cid, 'processed', 'candidate', 'zd', 'frame-001.png')
        if os.path.exists(p1):
            im = Image.open(p1)
            src_desc = 'production/frame-001'
        elif cid in gidx and os.path.exists(gidx[cid]):
            im = Image.open(gidx[cid])
            src_desc = 'gallery-index'
        else:
            zd_pngs = sorted(glob.glob(os.path.join(prod_root, cid, 'processed', 'candidate', 'zd', '*.png')))
            if zd_pngs:
                im = Image.open(zd_pngs[0])
                src_desc = os.path.basename(zd_pngs[0])
            else:
                res_list = sorted(glob.glob(os.path.join(ph_root, cid, 'zd', '*.res')))
                assert res_list, f'找不到生物 {cid} 的高清源文件'
                im = read_godot_res(res_list[0])
                src_desc = f'res:{os.path.basename(res_list[0])}'

        cropped = crop_alpha(im)
        # npc_zhw 原帧朝左，翻转为朝右以与全部 creatures/*.png 保持朝向一致
        if cid == 'npc_zhw':
            cropped = cropped.transpose(Image.FLIP_LEFT_RIGHT)
        cropped.save(os.path.join(out_dir, f'{cid}.png'))
        print(f'[生物] {cid:10s} <- {src_desc} ({cropped.size})')


def main():
    parser = argparse.ArgumentParser(description='导入 kunkunxunqin 人物/宠物/怪物高清素材')
    parser.add_argument('--src', default=r'E:\kunkunxunqin', help='kunkunxunqin 仓库路径')
    args = parser.parse_args()
    os.makedirs(OUT_DIR, exist_ok=True)
    import_roles(args.src)
    import_sect_npcs(args.src)
    import_creatures(args.src)
    print('导入完成：', OUT_DIR)


if __name__ == '__main__':
    main()
