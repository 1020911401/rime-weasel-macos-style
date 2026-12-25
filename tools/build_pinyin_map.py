# -*- coding: utf-8 -*-
"""从雾凇词库生成「拼音 -> 常用词」表（lua/pinyin_map.txt），供中文拼音拼写容错用。

用法：python tools/build_pinyin_map.py [cn_dicts目录] [输出文件]
格式：每行 `拼音(无空格)<TAB>w1|w2|...`（按词频降序，最多 5 个）
"""
import os
import re
import sys
import collections

CJK = re.compile(r'^[\u4e00-\u9fff]+$')
NUM = re.compile(r'^\d+(\.\d+)?$')
PY = re.compile(r'^[a-z ]+$')
DICTS = ["base.dict.yaml", "ext.dict.yaml", "tencent.dict.yaml", "others.dict.yaml"]
MAX_WORDS = 5
MIN_FREQ = 5000      # 常见词：词频 >= 5000 保留
CORPUS_MIN = 1       # 你自己语料里的词（zh_corpus.txt）不论词频都保留


def parse(path):
    out = []
    started = False
    with open(path, encoding='utf-8', errors='ignore') as f:
        for line in f:
            if not started:
                if line.strip() == '...':
                    started = True
                continue
            line = line.rstrip('\n')
            if not line or line.startswith('#'):
                continue
            parts = line.split('\t')
            if len(parts) < 2:
                continue
            w = parts[0]
            wt = 0.0
            py = None
            for p in parts[1:]:
                p = p.strip()
                if NUM.match(p):
                    wt = float(p)
                elif py is None and ' ' in p or (py is None and PY.match(p) and len(p) > 1):
                    if PY.match(p):
                        py = p
            if py is None:
                continue
            py = py.replace(' ', '')
            out.append((w, py, wt))
    return out


def main():
    here = os.path.dirname(os.path.abspath(__file__))
    src = sys.argv[1] if len(sys.argv) > 1 else os.path.join(os.environ["APPDATA"], "Rime", "cn_dicts")
    dst = sys.argv[2] if len(sys.argv) > 2 else os.path.join(here, "..", "rime-config", "lua", "pinyin_map.txt")
    table = collections.defaultdict(dict)
    for fn in DICTS:
        p = os.path.join(src, fn)
        if not os.path.exists(p):
            continue
        for w, py, wt in parse(p):
            if not CJK.match(w) or not (2 <= len(w) <= 6):
                continue
            if len(py) < 4 or not PY.match(py):
                continue
            d = table[py]
            if wt > d.get(w, 0):
                d[w] = wt
    # 语料里的词（用户自己的常用词）
    corpus_words = set()
    rimehud = os.path.join(os.environ.get("APPDATA", ""), "RimeImeHud")
    for fn in ("zh_corpus.txt", "zh_history.txt"):
        fp = os.path.join(rimehud, fn)
        if os.path.exists(fp):
            with open(fp, encoding="utf-8", errors="ignore") as f:
                for line in f:
                    w = line.strip()
                    if w and w != "__BRK__":
                        corpus_words.add(w)
    lines = []
    for py, d in table.items():
        kept = [(w, wt) for w, wt in d.items() if wt >= MIN_FREQ or w in corpus_words]
        if not kept:
            continue
        top = sorted(kept, key=lambda kv: (-kv[1], kv[0]))[:MAX_WORDS]
        lines.append(py + "\t" + "|".join(w for w, _ in top))
    lines.sort()
    with open(dst, "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(lines) + "\n")
    print("keys=%d bytes=%d -> %s" % (len(lines), os.path.getsize(dst), dst))
    for k in ["jintian", "fukejiancha", "baidaiyichang", "yiyuan", "jiancha"]:
        print(k, table.get(k) and sorted(table[k].items(), key=lambda kv: -kv[1])[:3])


if __name__ == '__main__':
    main()