# -*- coding: utf-8 -*-
"""从雾凇拼音词库生成「上一词 -> 下一词」联想补全表（pred_extra.txt）。

用法：python build_pred_extra.py [cn_dicts目录] [输出文件]
默认读 %APPDATA%\\Rime\\cn_dicts，输出同目录 ../lua/pred_extra.txt（仓库 rime-config/lua/pred_extra.txt）。
格式：每行 `前缀<TAB>候选1|候选2|...`（按词频降序，简化字）。
"""
import os
import re
import sys
import collections

CJK = re.compile(r'^[\u4e00-\u9fff]+$')
NUM = re.compile(r'^\d+(\.\d+)?$')
DICTS = ["base.dict.yaml", "ext.dict.yaml", "tencent.dict.yaml", "others.dict.yaml"]
MAX_PREFIXES = 80000
MAX_SUFFIX = 10
MAX_SUFFIX_LEN = 4


def parse(path):
    out = []
    started = False
    with open(path, encoding='utf-8') as f:
        for line in f:
            if not started:
                if line.strip() == '...':
                    started = True
                continue
            line = line.rstrip('\n')
            if not line or line.startswith('#'):
                continue
            parts = line.split('\t')
            w = parts[0]
            wt = 0.0
            for p in parts[1:]:
                p = p.strip()
                if NUM.match(p):
                    wt = float(p)
            out.append((w, wt))
    return out


def main():
    here = os.path.dirname(os.path.abspath(__file__))
    src = sys.argv[1] if len(sys.argv) > 1 else os.path.join(os.environ["APPDATA"], "Rime", "cn_dicts")
    dst = sys.argv[2] if len(sys.argv) > 2 else os.path.join(here, "..", "rime-config", "lua", "pred_extra.txt")

    words = {}
    tables = []
    for fn in DICTS:
        p = os.path.join(src, fn)
        if not os.path.exists(p):
            continue
        items = parse(p)
        tables.append(items)
        for w, wt in items:
            if CJK.match(w) and 1 <= len(w) <= 4 and wt > words.get(w, 0):
                words[w] = wt

    nxt = collections.defaultdict(dict)
    for items in tables:
        for w, wt in items:
            if wt <= 0 or not CJK.match(w) or not (3 <= len(w) <= 8):
                continue
            for pl in (1, 2, 3):
                if len(w) <= pl:
                    continue
                pre, suf = w[:pl], w[pl:]
                if len(pre) > 1 and pre not in words:
                    continue
                if len(suf) > MAX_SUFFIX_LEN:
                    continue
                if len(suf) > 1 and suf not in words:
                    continue
                d = nxt[pre]
                if wt > d.get(suf, 0):
                    d[suf] = wt

    ranked = sorted(nxt.items(), key=lambda kv: -sum(kv[1].values()))[:MAX_PREFIXES]
    lines = []
    for pre, d in ranked:
        top = sorted(d.items(), key=lambda kv: -kv[1])[:MAX_SUFFIX]
        lines.append(pre + "\t" + "|".join(s for s, _ in top))
    with open(dst, "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(lines) + "\n")
    print("prefixes=%d/%d lines=%d bytes=%d" % (len(ranked), len(nxt), len(lines), os.path.getsize(dst)))


if __name__ == '__main__':
    main()