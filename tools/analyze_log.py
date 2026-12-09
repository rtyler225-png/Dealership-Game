#!/usr/bin/env python3
"""
Analyze Dealership Tycoon game logs for balancing, gameplay bugs, UI/UX clipping/friction, and perf hitches.
Supports both structured Build 177+ logs ([session], [economy], [funnel], [loans], [city], [policy],
[diag], [ui], [ux], [perf], [error], [needs], [command]) and legacy logs ([day], [event]).

Usage:
  python tools/analyze_log.py [log_path] [--days N]
"""

from __future__ import annotations

import argparse
from collections import Counter, defaultdict
from pathlib import Path
import os
import re
import sys

LINE_RE = re.compile(r"^Day (\d+) (\d{2}:\d{2}) \[(\w+)\] (.*)$")


def find_latest_log() -> Path:
    appdata = os.environ.get("APPDATA")
    if not appdata:
        raise FileNotFoundError("APPDATA is not set and no log path was supplied.")
    logs_dir = Path(appdata) / "Godot" / "app_userdata" / "Dealership Tycoon" / "logs"
    files = sorted(logs_dir.glob("game-*.log"), key=lambda p: p.stat().st_mtime, reverse=True)
    if not files:
        raise FileNotFoundError(f"No game-*.log files found in {logs_dir}")
    return files[0]


def parse_kv_buckets(section: str) -> dict[str, int]:
    out: dict[str, int] = {}
    for item in section.split(","):
        item = item.strip()
        if "=" not in item:
            continue
        k, v = item.split("=", 1)
        try:
            out[k.strip()] = int(v.replace(",", "").strip())
        except ValueError:
            pass
    return out


def analyze(path: Path, last_days: int | None) -> int:
    text = path.read_text(encoding="utf-8", errors="replace")
    lines = text.splitlines()

    session_lines: list[str] = []
    footer_lines: list[str] = []
    economy_days: list[dict[str, str]] = []
    funnel_days: list[dict[str, str]] = []
    loan_days: list[dict[str, str]] = []
    city_days: list[dict[str, str]] = []
    policy_lines: list[tuple[int, str, str]] = []
    diag_lines: list[tuple[int, str, str]] = []
    save_lines: list[str] = []
    ui_clipped: list[str] = []
    ui_opens: Counter[str] = Counter()
    ux_lines: list[str] = []
    perf_days: list[str] = []
    perf_hitches: list[str] = []
    errors: list[str] = []
    refused_cmds: list[str] = []
    cmds_count: Counter[str] = Counter()
    day_lines: list[tuple[int, str]] = []
    needs_eod: list[tuple[str, str, int, int, float]] = []

    # Legacy fallback counters (if no [funnel] present)
    leg_arrivals: dict[int, int] = defaultdict(int)
    leg_sold: dict[int, int] = defaultdict(int)
    leg_walkouts: Counter[str] = Counter()

    inflows_total: Counter[str] = Counter()
    outflows_total: Counter[str] = Counter()
    walkouts_total: Counter[str] = Counter()

    for raw in lines:
        if raw.startswith("--- Session ended:"):
            footer_lines.append(raw)
            continue

        m = LINE_RE.match(raw)
        if not m:
            if "[error]" in raw:
                errors.append(raw)
            continue

        day = int(m.group(1))
        hhmm = m.group(2)
        cat = m.group(3)
        body = m.group(4)

        if cat == "session":
            session_lines.append(f"Day {day} {hhmm}: {body}")
        elif cat == "day":
            day_lines.append((day, body))
        elif cat == "economy":
            info: dict[str, str] = {"_raw": body, "Day": str(day)}
            for k in ("Day", "Cash", "Delta", "Equity", "Floorplan", "BankDebt", "Credit"):
                km = re.search(rf"\b{k}=([^\s|]+)", body)
                if km:
                    info[k] = km.group(1)
            in_m = re.search(r"In=\[([^\]]*)\]", body)
            out_m = re.search(r"Out=\[([^\]]*)\]", body)
            info["_in"] = in_m.group(1) if in_m else ""
            info["_out"] = out_m.group(1) if out_m else ""
            economy_days.append(info)
        elif cat == "funnel":
            info = {"_raw": body, "Day": str(day)}
            w_m = re.search(r"TopWalkouts=\[([^\]]*)\]", body)
            info["_walkouts"] = w_m.group(1) if w_m else ""
            for k in ("Day", "Arrivals", "Sold", "Deals", "Walkouts", "NoSpace"):
                km = re.search(rf"\b{k}=(\d+)", body)
                if km:
                    info[k] = km.group(1)
            funnel_days.append(info)
        elif cat == "loans":
            if "Open=" in body:
                loan_days.append({"Day": str(day), "_raw": body})
            else:
                diag_lines.append((day, hhmm, "[loan] " + body))
        elif cat == "city":
            city_days.append({"Day": str(day), "_raw": body})
        elif cat == "policy":
            policy_lines.append((day, hhmm, body))
        elif cat == "diag":
            diag_lines.append((day, hhmm, body))
        elif cat == "save":
            save_lines.append(f"Day {day} {hhmm}: {body}")
        elif cat == "ui":
            om = re.search(r"WindowOpened name=([^\s]+)", body)
            if om:
                ui_opens[om.group(1)] += 1
            if "clipped=True" in body:
                ui_clipped.append(f"Day {day} {hhmm}: {body}")
        elif cat == "ux":
            ux_lines.append(f"Day {day} {hhmm}: {body}")
        elif cat == "perf":
            if body.startswith("HITCH"):
                perf_hitches.append(f"Day {day} {hhmm}: {body}")
            else:
                perf_days.append(f"Day {day} {hhmm}: {body}")
        elif cat == "error":
            errors.append(f"Day {day} {hhmm}: {body}")
        elif cat == "command":
            cmd_name = body.split(" ", 1)[0]
            cmds_count[cmd_name] += 1
            if " REFUSED:" in body:
                refused_cmds.append(f"Day {day} {hhmm}: {body}")
        elif cat == "needs":
            nm = re.match(r"^(.+?) \(([^)]+)\) end of day: .*?Breaks taken: (\d+)\.(?: Walks: (\d+) \((\d+)m, max (\d+)m\), idle ([0-9.]+)h\.)?", body)
            if nm:
                name, role = nm.group(1), nm.group(2)
                walk_m = int(nm.group(5)) if nm.group(5) else 0
                max_m = int(nm.group(6)) if nm.group(6) else 0
                idle_h = float(nm.group(7)) if nm.group(7) else 0.0
                needs_eod.append((name, role, walk_m, max_m, idle_h))
        elif cat == "event":
            if body.startswith("CustomerArrived"):
                leg_arrivals[day] += 1
            elif body.startswith("CarSold"):
                leg_sold[day] += 1
            elif body.startswith("CustomerLeft"):
                rm = re.search(r"Reason = ([^,]+), Unhappy = (\w+)", body)
                if rm and not rm.group(1).startswith("Bought"):
                    leg_walkouts[f"{rm.group(1)} ({rm.group(2)})"] += 1

    # Apply --days filter to daily collections
    if last_days is not None and last_days > 0:
        economy_days = economy_days[-last_days:]
        funnel_days = funnel_days[-last_days:]
        loan_days = loan_days[-last_days:]
        city_days = city_days[-last_days:]
        day_lines = day_lines[-last_days:]
        perf_days = perf_days[-last_days:]

    for e in economy_days:
        for k, v in parse_kv_buckets(e.get("_in", "")).items():
            inflows_total[k] += v
        for k, v in parse_kv_buckets(e.get("_out", "")).items():
            outflows_total[k] += v

    for f in funnel_days:
        for k, v in parse_kv_buckets(f.get("_walkouts", "")).items():
            walkouts_total[k] += v

    print(f"=== Dealership Tycoon Log Analysis: {path.name} ({len(lines)} lines) ===")
    if session_lines:
        print("\n[1] Session Header(s)")
        for s in session_lines:
            print("  " + s)
    if footer_lines:
        for ft in footer_lines:
            print("  " + ft)

    print("\n[2] Economy & Financial Trajectory")
    if economy_days:
        first, last = economy_days[0], economy_days[-1]
        print(f"  Days logged: {len(economy_days)} (Day {first.get('Day')} -> Day {last.get('Day')})")
        print(f"  Latest snapshot: {last['_raw']}")
        if inflows_total or outflows_total:
            in_sum = sum(inflows_total.values())
            out_sum = sum(outflows_total.values())
            print(f"  Aggregated Inflows  (${in_sum:,}): " + ", ".join(f"{k}=${v:,}" for k, v in inflows_total.most_common()))
            print(f"  Aggregated Outflows (${out_sum:,}): " + ", ".join(f"{k}=${v:,}" for k, v in outflows_total.most_common()))
        if last_days is not None and len(economy_days) > 1:
            funnel_by_day = {f.get("Day"): f for f in funnel_days}
            print("  Day-by-day:")
            for e in economy_days:
                d = e.get("Day", "?")
                f = funnel_by_day.get(d, {})
                print(f"    Day {d:>3}: Cash=${int(e.get('Cash', 0)):>9,}  Delta={e.get('Delta', '0'):>9}  Arr={f.get('Arrivals', '-'):>3}  Sold={f.get('Sold', '-'):>2}  Walk={f.get('Walkouts', '-'):>3}")
    elif day_lines:
        print(f"  (Legacy log: {len(day_lines)} day summaries)")
        print(f"  First: {day_lines[0][1]}")
        print(f"  Last:  {day_lines[-1][1]}")
    else:
        print("  (No daily financial snapshots recorded — session ended before midnight)")

    print("\n[3] Sales Funnel, Stock Utilization & Walkouts")
    if funnel_days:
        tot_arr = sum(int(f.get("Arrivals", 0)) for f in funnel_days)
        tot_sold = sum(int(f.get("Sold", 0)) for f in funnel_days)
        tot_deals = sum(int(f.get("Deals", 0)) for f in funnel_days)
        tot_ns = sum(int(f.get("NoSpace", 0)) for f in funnel_days)
        conv = (tot_sold * 100.0 / tot_arr) if tot_arr > 0 else 0.0
        print(f"  Arrivals={tot_arr}, Deals={tot_deals}, Sold={tot_sold} ({conv:.1f}% conversion), NoSpace={tot_ns}")
        print("  Latest day funnel: " + funnel_days[-1]["_raw"])
        if walkouts_total:
            print("  Top walkout reasons: " + ", ".join(f"{k}={v}" for k, v in walkouts_total.most_common(8)))
    else:
        tot_arr = sum(leg_arrivals.values())
        tot_sold = sum(leg_sold.values())
        if tot_arr or leg_walkouts:
            conv = (tot_sold * 100.0 / tot_arr) if tot_arr > 0 else 0.0
            print(f"  (Event counts) Arrivals={tot_arr}, Sold={tot_sold} ({conv:.1f}% conversion)")
            for k, v in leg_walkouts.most_common(8):
                print(f"    {k}: {v}")
        else:
            print("  (No customer traffic recorded)")

    if loan_days or city_days:
        print("\n[4] Store Loans & City / Advertising")
        if loan_days:
            print("  Latest Loans: " + loan_days[-1]["_raw"])
        if city_days:
            print("  Latest City:  " + city_days[-1]["_raw"])

    print("\n[5] Policies, Diagnostics, Refused Commands & Errors")
    print(f"  Total Commands={sum(cmds_count.values())}, Refused={len(refused_cmds)}, Policies Logged={len(policy_lines)}, Diagnostics={len(diag_lines)}, Saves={len(save_lines)}, Errors={len(errors)}")
    if policy_lines:
        print("  Latest Policy: Day {0} {1} -> {2}".format(*policy_lines[-1]))
    for item in save_lines[-5:]:
        print("  [save] " + item)
    for item in diag_lines[:10]:
        print("  [diag] Day {0} {1}: {2}".format(*item))
    if len(diag_lines) > 10:
        print(f"  ... ({len(diag_lines) - 10} more [diag] lines)")
    for item in refused_cmds[:10]:
        print("  [REFUSED] " + item)
    for err in errors[:10]:
        print("  [ERROR] " + err)

    print("\n[6] UI/UX & Performance")
    print(f"  Windows opened: {dict(ui_opens)} | Clipped opens: {len(ui_clipped)} | UX friction flags: {len(ux_lines)} | Perf hitches: {len(perf_hitches)}")
    for c in ui_clipped[:10]:
        print("  [CLIPPED] " + c)
    for u in ux_lines[:10]:
        print("  [UX] " + u)
    for p in perf_days[-5:]:
        print("  [PERF] " + p)
    for h in perf_hitches[:5]:
        print("  [HITCH] " + h)

    if needs_eod:
        print("\n[7] Staff Workload & Walking (per-shift summaries)")
        by_person: dict[str, list[tuple[str, int, int, float]]] = defaultdict(list)
        for name, role, wm, mm, ih in needs_eod:
            by_person[f"{name} ({role})"].append((role, wm, mm, ih))
        ranked = sorted(
            ((k, sum(x[1] for x in v) / len(v), max(x[2] for x in v), sum(x[3] for x in v) / len(v)) for k, v in by_person.items()),
            key=lambda t: t[1],
            reverse=True,
        )
        for label, avg_walk, max_walk, avg_idle in ranked[:8]:
            print(f"  {label}: avgWalk={avg_walk:.0f}m/day, singleMaxWalk={max_walk}m, avgIdle={avg_idle:.1f}h/day")

    return 0


def main() -> int:
    parser = argparse.ArgumentParser(description="Analyze Dealership Tycoon diagnostic game logs.")
    parser.add_argument("log_path", nargs="?", help="Path to a game-*.log file (defaults to newest in APPDATA logs)")
    parser.add_argument("--days", type=int, default=None, help="Limit summary tables to the last N logged days")
    args = parser.parse_args()

    path = Path(args.log_path) if args.log_path else find_latest_log()
    if not path.is_file():
        print(f"Log file not found: {path}", file=sys.stderr)
        return 1
    return analyze(path, args.days)


if __name__ == "__main__":
    raise SystemExit(main())
