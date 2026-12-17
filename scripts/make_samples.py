# -*- coding: utf-8 -*-
"""生成脱敏合成样本（非真实票据、非真实二维码/条码，仅用于排版与导入验证）。
用法：python scripts/make_samples.py  （需要 Pillow）
"""
from __future__ import annotations

import os
import random
from PIL import Image, ImageDraw, ImageFont

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUT = os.path.join(ROOT, "samples")
FONT = "C:/Windows/Fonts/msyh.ttc"
FONT_B = "C:/Windows/Fonts/msyhbd.ttc"
FONT_S = "C:/Windows/Fonts/simsun.ttc"


def f(size: int, bold: bool = False, song: bool = False):
    path = FONT_S if song else (FONT_B if bold else FONT)
    return ImageFont.truetype(path, size)


def center(draw, box, text, font, fill=(17, 24, 39)):
    x0, y0, x1, y1 = box
    l, t, r, b = draw.textbbox((0, 0), text, font=font)
    draw.text((x0 + (x1 - x0 - (r - l)) / 2 - l, y0 + (y1 - y0 - (b - t)) / 2 - t), text, font=font, fill=fill)


def qr_like(draw, x, y, size, seed, color=(17, 24, 39)):
    rnd = random.Random(seed)
    n = 21
    cell = size / n
    for r in range(n):
        for c in range(n):
            if rnd.random() < 0.48:
                draw.rectangle([x + c * cell, y + r * cell, x + (c + 1) * cell - 1, y + (r + 1) * cell - 1], fill=color)
    for ox, oy in ((0, 0), (n - 7, 0), (0, n - 7)):
        draw.rectangle([x + ox * cell, y + oy * cell, x + (ox + 7) * cell, y + (oy + 7) * cell], fill=(255, 255, 255))
        draw.rectangle([x + ox * cell, y + oy * cell, x + (ox + 7) * cell, y + (oy + 7) * cell], outline=color, width=max(2, int(cell * 0.9)))
        draw.rectangle([x + (ox + 2) * cell, y + (oy + 2) * cell, x + (ox + 5) * cell, y + (oy + 5) * cell], fill=color)


def barcode(draw, x, y, w, h, seed, color=(17, 24, 39)):
    rnd = random.Random(seed)
    cx = x
    while cx < x + w - 3:
        bw = rnd.choice((2, 2, 3, 4, 6))
        draw.rectangle([cx, y, min(cx + bw, x + w), y + h], fill=color)
        cx += bw + rnd.choice((2, 2, 3, 4))


def stamp(draw, cx, cy, text="样张 仅供测试"):
    w, h = 300, 120
    draw.ellipse([cx - w / 2, cy - h / 2, cx + w / 2, cy + h / 2], outline=(200, 40, 40), width=5)
    draw.ellipse([cx - w / 2 + 12, cy - h / 2 + 12, cx + w / 2 - 12, cy + h / 2 - 12], outline=(200, 40, 40), width=2)
    center(draw, (cx - w / 2, cy - h / 2 + 18, cx + w / 2, cy - 4), text, f(30, True), (200, 40, 40))
    center(draw, (cx - w / 2, cy + 4, cx + w / 2, cy + h / 2 - 14), "DEMO ONLY", f(20, True), (200, 40, 40))


def invoice():
    img = Image.new("RGB", (1240, 840), (255, 255, 255))
    d = ImageDraw.Draw(img)
    d.rectangle([40, 40, 1200, 800], outline=(170, 80, 60), width=3)
    d.text((90, 62), "增值税电子普通发票（脱敏样张）", font=f(44, True), fill=(150, 50, 40))
    d.line([90, 128, 1150, 128], fill=(150, 50, 40), width=3)
    d.text((90, 146), "发票号码：DEMO-00001234", font=f(22), fill=(30, 30, 30))
    d.text((700, 146), "开票日期：2026年12月15日", font=f(22), fill=(30, 30, 30))
    d.text((90, 190), "购买方：示例客户有限公司（脱敏）", font=f(24, True), fill=(20, 20, 20))
    d.text((90, 228), "纳税人识别号：DEMO000000000000", font=f(22), fill=(30, 30, 30))
    d.text((640, 190), "销售方：示例商贸有限公司（脱敏）", font=f(24, True), fill=(20, 20, 20))
    d.text((640, 228), "纳税人识别号：DEMO111111111111", font=f(22), fill=(30, 30, 30))
    cols = [90, 430, 560, 700, 860, 1000, 1150]
    y0 = 290
    d.rectangle([90, y0, 1150, y0 + 46], fill=(250, 238, 232))
    for i, c in enumerate(cols):
        d.line([c, y0, c, y0 + 46 + 4 * 52], fill=(150, 110, 100), width=1)
    d.line([90, y0 + 46, 1150, y0 + 46], fill=(150, 110, 100), width=1)
    heads = ["项目名称", "规格", "单位", "数量", "单价", "金额"]
    for i, h in enumerate(heads):
        center(d, (cols[i], y0, cols[i + 1], y0 + 46), h, f(22, True))
    rows = [
        ["*办公用品* 文件夹", "A4", "个", "2", "12.50", "25.00"],
        ["*办公用品* 中性笔", "0.5mm", "盒", "1", "38.00", "38.00"],
        ["*办公用品* 打印纸", "A4/70g", "包", "1", "50.00", "50.00"],
    ]
    for r, row in enumerate(rows):
        y = y0 + 46 + r * 52
        d.line([90, y + 52, 1150, y + 52], fill=(150, 110, 100), width=1)
        for i, v in enumerate(row):
            center(d, (cols[i], y, cols[i + 1], y + 52), v, f(22))
    y = y0 + 46 + 3 * 52
    d.text((90, y + 14), "价税合计（大写）：壹佰壹拾叁元整", font=f(24, True), fill=(20, 20, 20))
    d.text((860, y + 14), "（小写）¥113.00", font=f(24, True), fill=(20, 20, 20))
    d.text((90, y + 62), "备注：脱敏合成样张，非真实票据，不可用于报销。", font=f(20), fill=(60, 60, 60))
    d.text((90, y + 94), "收款人：示例  复核：示例  开票人：示例", font=f(20), fill=(60, 60, 60))
    qr_like(d, 90, 650, 120, 11)
    d.text((222, 690), "示例二维码", font=f(18), fill=(90, 90, 90))
    d.text((222, 716), "不可扫描", font=f(18), fill=(90, 90, 90))
    stamp(d, 980, 690)
    img.save(os.path.join(OUT, "脱敏-发票样张.png"), dpi=(150, 150))


def waybill():
    img = Image.new("RGB", (800, 1200), (255, 255, 255))
    d = ImageDraw.Draw(img)
    d.rectangle([20, 20, 780, 1180], outline=(20, 20, 20), width=4)
    d.text((48, 44), "快递面单（脱敏样张）", font=f(40, True), fill=(20, 20, 20))
    d.text((500, 54), "DEMO EXPRESS", font=f(24, True), fill=(30, 80, 160))
    d.line([20, 112, 780, 112], fill=(20, 20, 20), width=3)
    d.text((48, 132), "收件人：示例收件人", font=f(30, True))
    d.text((48, 180), "电话：138****0000", font=f(26))
    d.text((48, 224), "地址：示例省示例市示例路 1 号 1 栋 101", font=f(24))
    d.line([20, 280, 780, 280], fill=(20, 20, 20), width=2)
    d.text((48, 296), "寄件人：示例寄件人  139****0000", font=f(24))
    d.text((48, 338), "寄件地址：示例省示例市样例街 8 号", font=f(24))
    d.line([20, 392, 780, 392], fill=(20, 20, 20), width=2)
    d.text((48, 412), "内件：演示文件（脱敏）", font=f(26))
    d.text((48, 456), "重量：0.50 kg        件数：1", font=f(24))
    d.rectangle([470, 420, 752, 700], outline=(20, 20, 20), width=3)
    center(d, (470, 430, 752, 690), "样", f(120, True), (210, 60, 60))
    barcode(d, 48, 760, 700, 120, 7)
    center(d, (48, 890, 748, 940), "DEMO 1234 5678 9012", f(34, True))
    d.line([20, 960, 780, 960], fill=(20, 20, 20), width=2)
    qr_like(d, 48, 980, 160, 23)
    d.text((240, 1000), "示例二维码（不可扫描）", font=f(22), fill=(60, 60, 60))
    d.text((240, 1044), "签收人：____________", font=f(24), fill=(30, 30, 30))
    d.text((240, 1090), "脱敏合成样张 · 非真实面单", font=f(22), fill=(150, 50, 40))
    img.save(os.path.join(OUT, "脱敏-快递面单样张.png"), dpi=(203, 203))


def screenshot_white():
    img = Image.new("RGB", (900, 560), (255, 255, 255))
    d = ImageDraw.Draw(img)
    d.rounded_rectangle([180, 120, 720, 440], radius=18, fill=(245, 247, 250), outline=(210, 215, 225), width=2)
    d.text((210, 144), "订单详情（脱敏截图样张）", font=f(30, True), fill=(20, 30, 50))
    d.text((210, 204), "订单号：DEMO-20261215-001", font=f(22), fill=(40, 50, 60))
    d.text((210, 244), "商品：演示商品 × 1", font=f(22), fill=(40, 50, 60))
    d.text((210, 284), "金额：¥ 88.00（示例）", font=f(22), fill=(40, 50, 60))
    d.text((210, 324), "状态：待发货（示例）", font=f(22), fill=(40, 50, 60))
    d.text((210, 384), "无 DPI 截图 · 白边较大", font=f(20), fill=(110, 120, 130))
    # 不写 dpi，模拟无可靠 DPI 的截图
    img.save(os.path.join(OUT, "脱敏-截图白边.png"))


def photo_exif():
    upright = Image.new("RGB", (700, 1000), (250, 246, 238))
    d = ImageDraw.Draw(upright)
    d.rectangle([40, 40, 660, 960], outline=(120, 90, 60), width=4)
    d.text((70, 80), "手机拍照样张（脱敏）", font=f(40, True), fill=(60, 40, 20))
    d.text((70, 160), "此图以 EXIF Orientation=6 保存。", font=f(24), fill=(60, 40, 20))
    d.text((70, 204), "导入后应自动摆正为竖向。", font=f(24), fill=(60, 40, 20))
    d.text((70, 248), "无可靠 DPI，需要输入 mm 确认尺寸。", font=f(24), fill=(60, 40, 20))
    d.rectangle([70, 340, 630, 620], fill=(255, 255, 255), outline=(120, 90, 60), width=2)
    d.text((90, 360), "示例单据内容", font=f(30, True), fill=(30, 30, 30))
    for i in range(4):
        d.text((90, 420 + i * 44), f"第 {i + 1} 行：脱敏文本 DEMO-{i + 1}", font=f(24), fill=(30, 30, 30))
    d.text((70, 880), "DEMO PHOTO SAMPLE", font=f(24, True), fill=(60, 40, 20))
    stored = upright.rotate(90, expand=True)
    exif = stored.getexif()
    exif[274] = 6
    stored.save(os.path.join(OUT, "脱敏-手机拍照-EXIF6.jpg"), quality=88, exif=exif)


def multipage_pdf():
    pages = []
    for i in range(1, 4):
        img = Image.new("RGB", (1240, 1754), (255, 255, 255))
        d = ImageDraw.Draw(img)
        band = [(40, 120, 200), (200, 110, 40), (30, 140, 110)][i - 1]
        d.rectangle([0, 0, 1240, 26], fill=band)
        d.text((90, 100), f"多页 PDF 脱敏样张 · 第 {i} 页", font=f(52, True), fill=(20, 20, 20))
        d.text((90, 190), f"这是第 {i} 页 / 共 3 页。", font=f(30), fill=(40, 40, 40))
        d.rectangle([90, 280, 1150, 520], outline=band, width=6)
        center(d, (90, 280, 1150, 520), f"PAGE {i}", f(140, True), band)
        d.text((90, 600), "仅用于验证多页 PDF 的选页导入与方向。", font=f(28), fill=(40, 40, 40))
        d.text((90, 660), "脱敏合成样张 · 非真实文件", font=f(26), fill=(120, 60, 60))
        pages.append(img)
    pages[0].save(os.path.join(OUT, "脱敏-多页文档.pdf"), "PDF", resolution=150.0, save_all=True, append_images=pages[1:])


def corrupt():
    with open(os.path.join(OUT, "脱敏-损坏文件.pdf"), "wb") as fp:
        fp.write(b"NOT A PDF - LitePrint corrupt sample (desensitized, synthetic)\n" * 4)


if __name__ == "__main__":
    os.makedirs(OUT, exist_ok=True)
    invoice()
    waybill()
    screenshot_white()
    photo_exif()
    multipage_pdf()
    corrupt()
    for name in sorted(os.listdir(OUT)):
        print(name, os.path.getsize(os.path.join(OUT, name)))