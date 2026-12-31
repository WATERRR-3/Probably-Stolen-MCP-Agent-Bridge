"""Pure-Python local objective wiki search over docs/rules_*.md (zero extra dependencies)."""

from __future__ import annotations

import re
from dataclasses import dataclass
from pathlib import Path
from typing import Any

DEFAULT_DOCS_DIR = Path(__file__).resolve().parent.parent / "docs"

# Bilingual alias expansion so both Chinese & English gameplay queries hit the right objective rules
_SYNONYMS: dict[str, tuple[str, ...]] = {
    "暗灯": ("black_lamp", "blacklamphelper", "暗灯", "foodthief", "pettythief", "展示柜"),
    "黑灯": ("black_lamp", "blacklamphelper", "暗灯"),
    "black_lamp": ("black_lamp", "blacklamphelper", "暗灯", "foodthief", "pettythief"),
    "blacklamp": ("black_lamp", "blacklamphelper", "暗灯"),
    "扒手": ("pettythief", "black_lamp", "暗灯", "扒手"),
    "小偷": ("thief", "foodthief", "pettythief", "black_lamp", "暗灯", "小偷"),
    "屠宰": ("machineautobatcher", "machineautobutcher", "自动屠宰机", "屠宰", "machineryrangeslider", "machine_set_widget"),
    "喂食": ("machinefeeddispenser", "自动喂食器", "喂食", "machineryslider", "machine_set_widget"),
    "加热板": ("machineheatingplate", "加热板", "machineryradiolist", "machine_set_widget"),
    "料斗": ("hopperhelper", "hopper_action", "料斗", "漏斗", "进料口", "出料口"),
    "冰箱": ("machinefridge", "冰箱", "fridge_upgrade_storage", "fridge_upgrade_power", "machine_special"),
    "谈价机": ("machinedealmaker", "谈价机", "deal_maker_activate", "machine_special"),
    "制瓶机": ("machinebottleprinter", "制瓶机", "bottle_printer_upgrade", "machine_special"),
    "标记笔": ("animalmarkhelper", "标记笔", "machineryradiolist", "machine_set_widget"),
    "台灯": ("storelamp", "breaklamp", "台灯"),
    "水培": ("machinehydroponic", "hydroponic", "水培", "plant", "种子"),
    "hydroponic": ("machinehydroponic", "hydroponic", "水培", "plant"),
    "化学": ("chemfinisher", "chemical", "chemscanner", "化学", "纯度", "制药"),
    "chem": ("chemfinisher", "chemical", "chemscanner", "化学", "纯度"),
    "机器": ("machine", "machinery", "机器", "模组", "供电", "耗电"),
    "machine": ("machine", "machinery", "机器", "模组", "供电"),
    "箱子": ("container", "crate", "box", "storage_bay", "smuggler_bay", "容器", "储物"),
    "crate": ("container", "crate", "box", "supplycrate", "补给箱", "容器"),
    "暗格": ("hidden", "hiddenelement", "storeposter", "smuggler_bay", "暗格", "海报", "走私舱"),
    "走私舱": ("smuggler_bay", "contrabandhelper", "走私舱", "隐藏", "安检"),
    "smuggler": ("smuggler_bay", "contrabandhelper", "走私舱", "隐藏", "安检"),
    "售货机": ("vending", "storevendingmachine", "storevendingfountain", "售货机", "售水机"),
    "vending": ("vending", "storevendingmachine", "storevendingfountain", "售货机", "售水机"),
    "改枪": ("gunmod", "gunhelper", "gunorder", "枪械", "改装", "配件槽"),
    "gun": ("gunmod", "gunhelper", "gunorder", "枪械", "改装"),
    "交易所": ("exchange", "exchangemanager", "barter", "交易所", "以物易物", "垃圾桶"),
    "exchange": ("exchange", "exchangemanager", "barter", "交易所", "以物易物"),
    "保险": ("insurance", "burglary", "保险", "盗窃", "daywithoutinsurance"),
    "insurance": ("insurance", "burglary", "保险", "盗窃"),
    "垃圾": ("garbage", "janitorial", "保洁", "垃圾", "涂鸦", "vandalism"),
    "garbage": ("garbage", "janitorial", "保洁", "垃圾"),
    "吸引力": ("attractiveness", "吸引力", "展示柜", "showcase", "富客", "预算"),
    "attractiveness": ("attractiveness", "吸引力", "展示柜", "showcase"),
    "鉴宝": ("appraisal", "inspection", "apphand", "ribwich", "plasma", "鉴宝", "估价", "赝品"),
    "假货": ("counterfeit", "confront", "cigarette", "stamp", "injector", "假货", "赝品", "质询"),
    "义体": ("aug", "aughelper", "shoot", "枪战", "义体"),
    "aug": ("aug", "aughelper", "shoot", "枪战", "义体"),
    "水产": ("aquaculture", "machineras", "鱼", "电鳗", "鲟鱼", "水产"),
    "水质": ("waterhelper", "water", "purifier", "纯水", "水质"),
    "标签机": ("labeler", "mislabel", "标签机", "伪标"),
    "夜生活": ("afterhour", "scav", "mapuimanager", "夜生活", "拾荒", "垃圾场"),
    "荒野": ("wildnetwork", "networkupgrade", "wildfavor", "荒野网络", "升级"),
    "声望": ("reputation", "storereputation", "派系", "声望", "特权"),
    "房租": ("rent", "mortgage", "buyout", "permit", "租金", "按揭", "买断", "许可"),
    "议价": ("bargain", "discount", "markup", "blackmail", "议价", "砍价", "加价"),
}


@dataclass(frozen=True, slots=True)
class WikiSection:
    source: str
    heading: str
    level: int
    body: str
    heading_lower: str
    body_lower: str
    is_type_dump: bool


_CACHE: dict[str, list[WikiSection]] = {}


def _parse_markdown_sections(path: Path) -> list[WikiSection]:
    text = path.read_text(encoding="utf-8", errors="replace")
    lines = text.splitlines()
    sections: list[WikiSection] = []

    current_heading = path.stem
    current_level = 1
    current_lines: list[str] = []
    heading_stack: dict[int, str] = {1: path.stem}

    def flush() -> None:
        body = "\n".join(current_lines).strip()
        if not body and current_level == 1:
            return
        display_heading = current_heading
        if current_level == 4 and 3 in heading_stack:
            display_heading = f"{heading_stack[3]} > {current_heading}"
        is_dump = "<details>" in body or "完整分组清单" in current_heading
        sections.append(
            WikiSection(
                source=path.name,
                heading=display_heading,
                level=current_level,
                body=body,
                heading_lower=display_heading.lower(),
                body_lower=body.lower(),
                is_type_dump=is_dump,
            )
        )

    for line in lines:
        m = re.match(r"^(#{1,4})\s+(.+?)\s*$", line)
        if m:
            flush()
            current_level = len(m.group(1))
            current_heading = m.group(2).strip()
            heading_stack[current_level] = current_heading
            for k in list(heading_stack.keys()):
                if k > current_level:
                    del heading_stack[k]
            current_lines = []
        else:
            current_lines.append(line)
    flush()
    return sections


def load_wiki_sections(docs_dir: Path | str | None = None) -> list[WikiSection]:
    root = Path(docs_dir) if docs_dir is not None else DEFAULT_DOCS_DIR
    cache_key = str(root.resolve())
    if cache_key in _CACHE:
        return _CACHE[cache_key]

    sections: list[WikiSection] = []
    if root.exists():
        for md_path in sorted(root.glob("rules_*.md")):
            sections.extend(_parse_markdown_sections(md_path))
    _CACHE[cache_key] = sections
    return sections


def _expand_query_terms(query: str) -> tuple[list[str], list[str]]:
    """Return (primary_terms, expanded_terms) extracted from mixed Chinese/English queries."""
    raw = (query or "").strip().lower()
    if not raw:
        return [], []

    primary: list[str] = []
    for tok in re.findall(r"[a-z0-9_]+|[\u4e00-\u9fff]+", raw):
        if tok and tok not in primary:
            primary.append(tok)

    expanded: list[str] = []
    for term in list(primary):
        if term in _SYNONYMS:
            for syn in _SYNONYMS[term]:
                if syn not in primary and syn not in expanded:
                    expanded.append(syn)
        # Also match Chinese substring keys inside longer Chinese phrases (e.g., "水培箱" -> "水培")
        for key, syns in _SYNONYMS.items():
            if len(key) >= 2 and key in term:
                for syn in syns:
                    if syn not in primary and syn not in expanded:
                        expanded.append(syn)
    return primary, expanded


def _extract_focused_excerpt(sec: WikiSection, terms: list[str], budget: int) -> str:
    body = sec.body.strip()
    if len(body) <= budget:
        return body

    # Try to keep lines containing matched terms with small surrounding context
    lines = body.splitlines()
    hit_indices = [
        i for i, ln in enumerate(lines)
        if any(t in ln.lower() for t in terms)
    ]
    if not hit_indices:
        return body[: max(80, budget - 3)].rstrip() + "..."

    kept: list[str] = []
    used: set[int] = set()
    total = 0
    for idx in hit_indices:
        start = max(0, idx - 1)
        end = min(len(lines), idx + 3)
        for j in range(start, end):
            if j in used:
                continue
            ln = lines[j]
            if total + len(ln) + 1 > budget:
                break
            kept.append(ln)
            used.add(j)
            total += len(ln) + 1
        if total >= budget - 40:
            break

    excerpt = "\n".join(kept).strip()
    if not excerpt:
        return body[: max(80, budget - 3)].rstrip() + "..."
    if len(excerpt) < len(body):
        excerpt += "\n..."
    return excerpt


def search_wiki(
    query: str,
    *,
    max_chars: int = 2500,
    max_results: int = 5,
    docs_dir: Path | str | None = None,
) -> dict[str, Any]:
    """Search objective mechanics in docs/rules_*.md using Chinese/English keywords."""
    sections = load_wiki_sections(docs_dir)
    max_chars = max(300, int(max_chars))
    cleaned_query = (query or "").strip()

    if not sections:
        return {
            "ok": False,
            "query": cleaned_query,
            "error": "No docs/rules_*.md files found to index.",
            "matchCount": 0,
            "results": [],
            "text": "",
        }

    if not cleaned_query:
        # Return concise topic index
        toc_lines = [
            f"- [{s.source}] {s.heading}"
            for s in sections
            if s.level <= 2 and not s.is_type_dump
        ]
        toc_text = "\n".join(toc_lines)[:max_chars]
        return {
            "ok": True,
            "query": "",
            "matchCount": len(toc_lines),
            "results": [{"source": "index", "heading": "Available Wiki Topics", "excerpt": toc_text}],
            "text": toc_text,
        }

    primary, expanded = _expand_query_terms(cleaned_query)
    all_terms = primary + expanded
    scored: list[tuple[float, WikiSection]] = []

    for sec in sections:
        score = 0.0
        primary_hits = 0

        for t in primary:
            in_h = t in sec.heading_lower
            in_b = t in sec.body_lower
            if in_h:
                score += 12.0
                primary_hits += 1
            elif in_b:
                score += 4.5 + min(4.0, sec.body_lower.count(t) * 0.6)
                primary_hits += 1

        for t in expanded:
            if t in sec.heading_lower:
                score += 5.0
            elif t in sec.body_lower:
                score += 1.5 + min(2.0, sec.body_lower.count(t) * 0.3)

        if score <= 0.0:
            continue

        # Multi-term coverage boost
        if len(primary) > 1 and primary_hits == len(primary):
            score += 6.0

        # Penalize giant raw class-list dumps unless query explicitly targets a specific helper name
        if sec.is_type_dump:
            score *= 0.25 if primary_hits == 0 else 0.45

        scored.append((score, sec))

    scored.sort(key=lambda x: x[0], reverse=True)
    top_sections = [s for _, s in scored[: max(1, int(max_results))]]

    results: list[dict[str, str]] = []
    chunks: list[str] = []
    remaining = max_chars
    per_item_cap = max(320, max_chars // max(1, min(len(top_sections), 3)))

    for sec in top_sections:
        if remaining < 120:
            break
        header = f"### [{sec.source}] {sec.heading}\n"
        budget = min(per_item_cap, remaining - len(header) - 4)
        if budget < 80:
            break
        excerpt = _extract_focused_excerpt(sec, all_terms, budget)
        block = header + excerpt
        chunks.append(block)
        results.append({"source": sec.source, "heading": sec.heading, "excerpt": excerpt})
        remaining -= len(block) + 2

    combined = "\n\n".join(chunks)
    if len(combined) > max_chars:
        combined = combined[: max_chars - 3].rstrip() + "..."

    return {
        "ok": True,
        "query": cleaned_query,
        "matchCount": len(results),
        "results": results,
        "text": combined,
    }
