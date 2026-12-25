# -*- coding: utf-8 -*-
r"""把导出的聊天记录 / 文案 / 文档切词后写成联想语料，供输入法个人联想使用。

用法：
  python tools/import_corpus.py [--out 路径] [--max-tokens N] <文件或目录> [更多文件或目录...]

默认输出 %APPDATA%\RimeImeHud\zh_corpus.txt（每行一个词，"__BRK__" 为句子边界）。
输入支持 .txt / .md（UTF-8，其它编码尝试 gbk）；目录会递归收集。
分词用雾凇拼音词库做正向最大匹配（%APPDATA%\Rime\cn_dicts），非中文处断句。
"""
import os
import re
import sys
import collections

CJK = re.compile(r'[\u4e00-\u9fff]')
NUM = re.compile(r'^\d+(\.\d+)?$')
DICTS = ["base.dict.yaml", "ext.dict.yaml", "tencent.dict.yaml", "others.dict.yaml"]
MAX_WORD = 8
MAX_CTX = 12  # 上下文最长字数（pred_zh.lua 的 CTX_MAX 必须一致）


def load_vocab():
    vocab = set()
    base = os.path.join(os.environ.get("APPDATA", ""), "Rime", "cn_dicts")
    for fn in DICTS:
        p = os.path.join(base, fn)
        if not os.path.exists(p):
            continue
        started = False
        with open(p, encoding="utf-8", errors="ignore") as f:
            for line in f:
                if not started:
                    if line.strip() == "...":
                        started = True
                    continue
                w = line.split("\t", 1)[0].strip()
                if w and 1 <= len(w) <= MAX_WORD and all(CJK.match(ch) for ch in w):
                    vocab.add(w)
    return vocab


def tokenize(text, vocab):
    """FMM 分词；返回词列表（非中文/未登录字处插入 __BRK__ 断句）"""
    out = []
    i, n = 0, len(text)
    while i < n:
        ch = text[i]
        if not CJK.match(ch):
            if out and out[-1] != "__BRK__":
                out.append("__BRK__")
            i += 1
            continue
        matched = ch
        for L in range(min(MAX_WORD, n - i), 1, -1):
            seg = text[i:i + L]
            if seg in vocab:
                matched = seg
                break
        out.append(matched)
        i += len(matched)
    if out and out[-1] != "__BRK__":
        out.append("__BRK__")
    return out


def read_text(path):
    for enc in ("utf-8", "utf-8-sig", "gbk", "gb18030"):
        try:
            with open(path, encoding=enc) as f:
                return f.read()
        except (UnicodeDecodeError, UnicodeError):
            continue
        except OSError:
            return ""
    return ""


def collect(paths):
    files = []
    for p in paths:
        if os.path.isdir(p):
            for root, _, names in os.walk(p):
                for nm in sorted(names):
                    if nm.lower().endswith((".txt", ".md")):
                        files.append(os.path.join(root, nm))
        elif os.path.isfile(p):
            files.append(p)
    # 去重（同一内容/同一路径）
    seen = set()
    uniq = []
    for f in files:
        rp = os.path.abspath(f)
        if rp in seen:
            continue
        seen.add(rp)
        uniq.append(rp)
    return uniq


def build_stats(clean, out_path):
    """由词序列生成联想统计：zh_ctx.txt（3~MAX_CTX 字上下文）、zh_uni.txt、zh_bi.txt、zh_tri.txt。"""
    ctx_path = os.path.join(os.path.dirname(out_path), "zh_ctx.txt")
    # 句子级上下文统计：用前面 3~12 个字（跨词）预测下一个词
    ctx = collections.defaultdict(dict)
    uni = collections.Counter()
    bi = collections.defaultdict(dict)
    tri = collections.defaultdict(dict)
    buf = ""
    prev = None
    prev2 = None
    for t in clean:
        if t == "__BRK__":
            buf = ""
            prev = None
            prev2 = None
            continue
        uni[t] += 1
        if prev is not None:
            d = bi[prev]
            d[t] = d.get(t, 0) + 1
            if prev2 is not None:
                d2 = tri[prev2 + "\1" + prev]
                d2[t] = d2.get(t, 0) + 1
        prev2, prev = prev, t
        for L in range(3, min(MAX_CTX, len(buf)) + 1):
            key = buf[-L:]
            d = ctx[key]
            d[t] = d.get(t, 0) + 1
        buf = (buf + t)[-MAX_CTX:]
    lines = []
    for key, d in ctx.items():
        if sum(d.values()) < 2:
            continue
        top = sorted(d.items(), key=lambda kv: -kv[1])[:4]
        lines.append(key + "\t" + "|".join("%s=%d" % (w, n) for w, n in top))
    lines.sort()
    with open(ctx_path, "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(lines) + "\n")
    print("ctx keys=%d kept=%d bytes=%d -> %s" % (len(ctx), len(lines), os.path.getsize(ctx_path), ctx_path))

    # 词级 uni / bi / tri 统计，供打分重排
    base = os.path.dirname(out_path)
    uni_path = os.path.join(base, "zh_uni.txt")
    with open(uni_path, "w", encoding="utf-8", newline="\n") as f:
        for w, n in sorted(uni.items(), key=lambda kv: (-kv[1], kv[0])):
            f.write("%s\t%d\n" % (w, n))
    bi_path = os.path.join(base, "zh_bi.txt")
    bi_lines = []
    for a, d in bi.items():
        for b, n in d.items():
            if n >= 2:
                bi_lines.append("%s\t%s\t%d" % (a, b, n))
    bi_lines.sort()
    with open(bi_path, "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(bi_lines) + "\n")
    tri_path = os.path.join(base, "zh_tri.txt")
    tri_lines = []
    for k, d in tri.items():
        a, b = k.split("\1", 1)
        for c, n in d.items():
            if n >= 2:
                tri_lines.append("%s\t%s\t%s\t%d" % (a, b, c, n))
    tri_lines.sort()
    with open(tri_path, "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(tri_lines) + "\n")
    print("uni=%d bi_kept=%d tri_kept=%d -> %s" % (
        len(uni), len(bi_lines), len(tri_lines), base))


def main():
    args = sys.argv[1:]
    out_path = os.path.join(os.environ.get("APPDATA", ""), "RimeImeHud", "zh_corpus.txt")
    max_tokens = 300000
    rebuild = False
    paths = []
    i = 0
    while i < len(args):
        if args[i] == "--out" and i + 1 < len(args):
            out_path = args[i + 1]
            i += 2
        elif args[i] == "--max-tokens" and i + 1 < len(args):
            max_tokens = int(args[i + 1])
            i += 2
        elif args[i] == "--rebuild":
            rebuild = True
            i += 1
        else:
            paths.append(args[i])
            i += 1
    if rebuild:
        # 只重算统计文件，沿用已分词的 zh_corpus.txt（换上下文长度时用）
        clean = [l.rstrip("\n") for l in open(out_path, encoding="utf-8") if l.strip()]
        build_stats(clean, out_path)
        return 0
    if not paths:
        print(__doc__)
        return 1
    vocab = load_vocab()
    files = collect(paths)
    tokens = []
    for f in files:
        text = read_text(f)
        if not text:
            continue
        toks = tokenize(text, vocab)
        for t in toks:
            tokens.append(t)
            if len(tokens) >= max_tokens:
                break
        if len(tokens) >= max_tokens:
            break
    # 去掉开头/连续重复的 __BRK__
    clean = []
    for t in tokens:
        if t == "__BRK__":
            if clean and clean[-1] == "__BRK__":
                continue
        clean.append(t)
    os.makedirs(os.path.dirname(out_path), exist_ok=True)
    with open(out_path, "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(clean) + "\n")
    words = [t for t in clean if t != "__BRK__"]
    print("files=%d tokens=%d words=%d unique=%d -> %s" % (
        len(files), len(clean), len(words), len(set(words)), out_path))
    build_stats(clean, out_path)
    print("sample:", " ".join(clean[:40]))
    return 0


if __name__ == "__main__":
    sys.exit(main())