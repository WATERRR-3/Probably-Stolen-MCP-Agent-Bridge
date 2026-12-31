"""Persistent SQLite run memory and JSONL replay logger for the autonomous AI player."""

from __future__ import annotations

import json
import sqlite3
from collections import deque
from datetime import datetime, timezone
from pathlib import Path
from typing import Any


def _utc_now_iso() -> str:
    return datetime.now(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")


def _extract_day_number(state: dict[str, Any]) -> tuple[int, str]:
    store = state.get("store") or {}
    # Prefer v1.0 real day counter (StoreStation.GetDayCounter())
    real_day = store.get("day")
    if isinstance(real_day, (int, float)) and int(real_day) > 0:
        day_int = int(real_day)
        weekday_name = store.get("weekdayName")
        date_str = f"Day {day_int} ({weekday_name})" if weekday_name else f"Day {day_int}"
        return day_int, date_str

    date = store.get("date")
    if isinstance(date, dict):
        day = int(date.get("day", 0) or 0)
        month = int(date.get("month", 0) or 0)
        year = int(date.get("year", 0) or 0)
        weekday_name = date.get("weekdayName")
        day_index = day if (year == 0 and month == 0) else (year * 365 + month * 31 + day)
        if weekday_name:
            date_str = f"Day {day} ({weekday_name})"
        else:
            date_str = f"Y{year}-M{month}-D{day}" if (year or month) else f"Day {day}"
        return day_index, date_str
    return 0, "Unknown"


class RunMemory:
    """Tracks multi-day financial ledger, item cost basis, resale stats, notes, and JSONL logs."""

    def __init__(
        self,
        db_path: str | Path = "auto_player/data/run_memory.db",
        *,
        log_dir: str | Path | None = "auto_player/logs",
        ring_size: int = 16,
        enable_jsonl: bool = True,
    ) -> None:
        self.db_path_str = str(db_path)
        self.is_in_memory = self.db_path_str == ":memory:"
        if not self.is_in_memory:
            Path(self.db_path_str).parent.mkdir(parents=True, exist_ok=True)

        self._conn = sqlite3.connect(self.db_path_str)
        self._conn.row_factory = sqlite3.Row
        self._init_schema()

        self.recent_buffer: deque[dict[str, Any]] = deque(maxlen=max(4, int(ring_size)))
        self._load_recent_events()

        self._current_day_index: int | None = None
        self._owned_snapshot: dict[int, dict[str, Any]] = {}

        self.log_path: Path | None = None
        self._log_file: Any = None
        if enable_jsonl and log_dir is not None:
            log_root = Path(log_dir)
            log_root.mkdir(parents=True, exist_ok=True)
            stamp = datetime.now().strftime("%Y%m%d_%H%M%S")
            self.log_path = log_root / f"run_{stamp}.jsonl"
            self._log_file = self.log_path.open("a", encoding="utf-8")

    def close(self) -> None:
        if self._log_file is not None:
            try:
                self._log_file.flush()
                self._log_file.close()
            except Exception:
                pass
            self._log_file = None
        try:
            self._conn.close()
        except Exception:
            pass

    def __enter__(self) -> "RunMemory":
        return self

    def __exit__(self, exc_type: Any, exc: Any, tb: Any) -> None:
        self.close()

    def _init_schema(self) -> None:
        cur = self._conn.cursor()
        cur.executescript(
            """
            CREATE TABLE IF NOT EXISTS day_ledger (
                day_index INTEGER PRIMARY KEY,
                date_str TEXT NOT NULL,
                start_cash REAL NOT NULL,
                end_cash REAL NOT NULL,
                rent_value REAL NOT NULL DEFAULT 0,
                day_until_rent INTEGER NOT NULL DEFAULT 0,
                net_change REAL NOT NULL DEFAULT 0,
                deals_closed INTEGER NOT NULL DEFAULT 0,
                items_bought INTEGER NOT NULL DEFAULT 0,
                items_sold INTEGER NOT NULL DEFAULT 0,
                updated_at TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS item_stats (
                identifier TEXT PRIMARY KEY,
                name TEXT NOT NULL,
                times_bought INTEGER NOT NULL DEFAULT 0,
                total_buy_cost REAL NOT NULL DEFAULT 0,
                avg_buy_price REAL NOT NULL DEFAULT 0,
                times_sold INTEGER NOT NULL DEFAULT 0,
                total_sell_revenue REAL NOT NULL DEFAULT 0,
                avg_sell_price REAL NOT NULL DEFAULT 0,
                last_seen_day INTEGER NOT NULL DEFAULT 0
            );

            CREATE TABLE IF NOT EXISTS owned_cost_basis (
                unique_id INTEGER PRIMARY KEY,
                identifier TEXT NOT NULL,
                name TEXT NOT NULL,
                bought_price REAL NOT NULL DEFAULT 0,
                unit_value REAL NOT NULL DEFAULT 0,
                acquired_day INTEGER NOT NULL DEFAULT 0
            );

            CREATE TABLE IF NOT EXISTS strategic_notes (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                day_index INTEGER NOT NULL DEFAULT 0,
                note TEXT NOT NULL,
                created_at TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS recent_events (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                day_index INTEGER NOT NULL DEFAULT 0,
                scene TEXT NOT NULL,
                source TEXT NOT NULL,
                thought TEXT NOT NULL,
                action TEXT NOT NULL,
                ok INTEGER NOT NULL,
                message TEXT NOT NULL,
                created_at TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS meta (
                key TEXT PRIMARY KEY,
                value TEXT NOT NULL,
                updated_at TEXT NOT NULL
            );
            """
        )
        self._conn.commit()

    def _load_recent_events(self) -> None:
        rows = self._conn.execute(
            """
            SELECT day_index, scene, source, thought, action, ok, message, created_at
            FROM recent_events
            ORDER BY id DESC
            LIMIT ?
            """,
            (self.recent_buffer.maxlen,),
        ).fetchall()
        for row in reversed(rows):
            self.recent_buffer.append(
                {
                    "day": row["day_index"],
                    "scene": row["scene"],
                    "source": row["source"],
                    "thought": row["thought"],
                    "action": row["action"],
                    "ok": bool(row["ok"]),
                    "message": row["message"],
                }
            )

    def observe_state(self, state: dict[str, Any]) -> None:
        """Update day ledger & cost-basis table from the latest game state snapshot."""
        if not state.get("ok") or state.get("scene") != "store":
            return

        store = state.get("store") or {}
        cash = float(store.get("cash", 0) or 0)
        rent_value = float(store.get("rentValue", 0) or 0)
        day_until_rent = int(store.get("dayUntilRent", 0) or 0)
        day_index, date_str = _extract_day_number(state)

        if day_index > 0:
            self._current_day_index = day_index
            row = self._conn.execute(
                "SELECT start_cash FROM day_ledger WHERE day_index = ?",
                (day_index,),
            ).fetchone()
            now = _utc_now_iso()
            if row is None:
                self._conn.execute(
                    """
                    INSERT INTO day_ledger (
                        day_index, date_str, start_cash, end_cash, rent_value,
                        day_until_rent, net_change, deals_closed, items_bought, items_sold, updated_at
                    ) VALUES (?, ?, ?, ?, ?, ?, 0, 0, 0, 0, ?)
                    """,
                    (day_index, date_str, cash, cash, rent_value, day_until_rent, now),
                )
            else:
                start_cash = float(row["start_cash"])
                self._conn.execute(
                    """
                    UPDATE day_ledger
                    SET date_str = ?, end_cash = ?, rent_value = ?, day_until_rent = ?,
                        net_change = ?, updated_at = ?
                    WHERE day_index = ?
                    """,
                    (date_str, cash, rent_value, day_until_rent, cash - start_cash, now, day_index),
                )

        # Sync owned items cost basis from inventories
        inventories = state.get("inventories")
        if isinstance(inventories, dict):
            current_owned: dict[int, dict[str, Any]] = {}
            for items in inventories.values():
                if not isinstance(items, list):
                    continue
                for item in items:
                    if not isinstance(item, dict) or not item.get("isOwned"):
                        continue
                    uid = int(item.get("uniqueId", 0) or 0)
                    if uid <= 0:
                        continue
                    current_owned[uid] = item
                    bought_price = float(item.get("boughtPrice", 0) or 0)
                    unit_value = float(item.get("unitValue", 0) or 0)
                    identifier = str(item.get("identifier") or item.get("name") or f"item_{uid}")
                    name = str(item.get("name") or identifier)
                    self._conn.execute(
                        """
                        INSERT INTO owned_cost_basis (unique_id, identifier, name, bought_price, unit_value, acquired_day)
                        VALUES (?, ?, ?, ?, ?, ?)
                        ON CONFLICT(unique_id) DO UPDATE SET
                            identifier = excluded.identifier,
                            name = excluded.name,
                            bought_price = CASE WHEN excluded.bought_price > 0 THEN excluded.bought_price ELSE owned_cost_basis.bought_price END,
                            unit_value = excluded.unit_value
                        """,
                        (uid, identifier, name, bought_price, unit_value, day_index),
                    )
            self._owned_snapshot = current_owned

        self._conn.commit()

    def record_trade(
        self,
        kind: str,
        *,
        identifier: str,
        name: str,
        price: float,
        unique_id: int | None = None,
        day_index: int | None = None,
    ) -> None:
        """Record a completed buy or sell trade into item_stats and day_ledger."""
        day = day_index if day_index is not None else (self._current_day_index or 0)
        price_val = max(0.0, float(price))
        ident = identifier or name or "unknown"
        display = name or ident

        row = self._conn.execute(
            "SELECT * FROM item_stats WHERE identifier = ?",
            (ident,),
        ).fetchone()

        if row is None:
            tb = 1 if kind == "buy" else 0
            tc = price_val if kind == "buy" else 0.0
            ts = 1 if kind == "sell" else 0
            tr = price_val if kind == "sell" else 0.0
            self._conn.execute(
                """
                INSERT INTO item_stats (
                    identifier, name, times_bought, total_buy_cost, avg_buy_price,
                    times_sold, total_sell_revenue, avg_sell_price, last_seen_day
                ) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?)
                """,
                (ident, display, tb, tc, tc / tb if tb else 0.0, ts, tr, tr / ts if ts else 0.0, day),
            )
        else:
            tb = int(row["times_bought"]) + (1 if kind == "buy" else 0)
            tc = float(row["total_buy_cost"]) + (price_val if kind == "buy" else 0.0)
            ts = int(row["times_sold"]) + (1 if kind == "sell" else 0)
            tr = float(row["total_sell_revenue"]) + (price_val if kind == "sell" else 0.0)
            self._conn.execute(
                """
                UPDATE item_stats
                SET name = ?, times_bought = ?, total_buy_cost = ?, avg_buy_price = ?,
                    times_sold = ?, total_sell_revenue = ?, avg_sell_price = ?, last_seen_day = ?
                WHERE identifier = ?
                """,
                (
                    display,
                    tb,
                    tc,
                    tc / tb if tb else 0.0,
                    ts,
                    tr,
                    tr / ts if ts else 0.0,
                    day,
                    ident,
                ),
            )

        if kind == "buy" and unique_id is not None and unique_id > 0:
            self._conn.execute(
                """
                INSERT INTO owned_cost_basis (unique_id, identifier, name, bought_price, unit_value, acquired_day)
                VALUES (?, ?, ?, ?, ?, ?)
                ON CONFLICT(unique_id) DO UPDATE SET bought_price = excluded.bought_price
                """,
                (unique_id, ident, display, price_val, price_val, day),
            )
        elif kind == "sell" and unique_id is not None and unique_id > 0:
            self._conn.execute("DELETE FROM owned_cost_basis WHERE unique_id = ?", (unique_id,))

        if day > 0:
            if kind == "buy":
                self._conn.execute(
                    """
                    UPDATE day_ledger
                    SET deals_closed = deals_closed + 1, items_bought = items_bought + 1, updated_at = ?
                    WHERE day_index = ?
                    """,
                    (_utc_now_iso(), day),
                )
            elif kind == "sell":
                self._conn.execute(
                    """
                    UPDATE day_ledger
                    SET deals_closed = deals_closed + 1, items_sold = items_sold + 1, updated_at = ?
                    WHERE day_index = ?
                    """,
                    (_utc_now_iso(), day),
                )

        self._conn.commit()

    def get_cost_basis(self, unique_id: int) -> float | None:
        row = self._conn.execute(
            "SELECT bought_price FROM owned_cost_basis WHERE unique_id = ?",
            (unique_id,),
        ).fetchone()
        if row is None:
            return None
        val = float(row["bought_price"])
        return val if val > 0 else None

    def get_item_stat(self, identifier: str) -> dict[str, Any] | None:
        row = self._conn.execute(
            "SELECT * FROM item_stats WHERE identifier = ?",
            (identifier,),
        ).fetchone()
        return dict(row) if row is not None else None

    def add_note(self, note: str, *, day_index: int | None = None) -> None:
        cleaned = (note or "").strip()
        if not cleaned:
            return
        day = day_index if day_index is not None else (self._current_day_index or 0)
        # Avoid spamming exact duplicate of latest note
        latest = self._conn.execute(
            "SELECT note FROM strategic_notes ORDER BY id DESC LIMIT 1"
        ).fetchone()
        if latest is not None and latest["note"] == cleaned:
            return
        self._conn.execute(
            "INSERT INTO strategic_notes (day_index, note, created_at) VALUES (?, ?, ?)",
            (day, cleaned[:300], _utc_now_iso()),
        )
        self._conn.commit()

    def get_recent_notes(self, limit: int = 6) -> list[dict[str, Any]]:
        rows = self._conn.execute(
            "SELECT day_index, note FROM strategic_notes ORDER BY id DESC LIMIT ?",
            (limit,),
        ).fetchall()
        return [{"day": r["day_index"], "note": r["note"]} for r in reversed(rows)]

    def get_recent_ledger(self, limit: int = 5) -> list[dict[str, Any]]:
        rows = self._conn.execute(
            """
            SELECT day_index, date_str, start_cash, end_cash, rent_value, day_until_rent,
                   net_change, deals_closed, items_bought, items_sold
            FROM day_ledger
            ORDER BY day_index DESC
            LIMIT ?
            """,
            (limit,),
        ).fetchall()
        return [dict(r) for r in reversed(rows)]

    def get_top_item_stats(self, limit: int = 10) -> list[dict[str, Any]]:
        rows = self._conn.execute(
            """
            SELECT identifier, name, times_bought, avg_buy_price, times_sold, avg_sell_price
            FROM item_stats
            ORDER BY (times_bought + times_sold) DESC, last_seen_day DESC
            LIMIT ?
            """,
            (limit,),
        ).fetchall()
        return [dict(r) for r in rows]

    def record_tick(
        self,
        *,
        step: int,
        state: dict[str, Any],
        source: str,
        thought: str,
        plan_note: str,
        actions: list[dict[str, Any]],
        results: list[dict[str, Any]],
        state_hash: str,
    ) -> None:
        """Append step telemetry to the in-memory ring buffer, SQLite, and JSONL replay file."""
        day_index, date_str = _extract_day_number(state)
        scene = str(state.get("scene") or "unknown")
        store = state.get("store") or {}
        client = state.get("client") or {}
        action_summary = "; ".join(
            a.get("action", "?") + (f"({a.get('params')})" if a.get("params") else "")
            for a in actions
        )
        all_ok = all(bool(r.get("ok")) for r in results) if results else True
        msg = "; ".join(
            str(r.get("message") or r.get("error") or ("ok" if r.get("ok") else "fail"))
            for r in results
        )[:240]

        entry = {
            "day": day_index,
            "scene": scene,
            "source": source,
            "thought": thought[:200],
            "action": action_summary[:180],
            "ok": all_ok,
            "message": msg,
        }
        self.recent_buffer.append(entry)

        self._conn.execute(
            """
            INSERT INTO recent_events (day_index, scene, source, thought, action, ok, message, created_at)
            VALUES (?, ?, ?, ?, ?, ?, ?, ?)
            """,
            (
                day_index,
                scene,
                source,
                entry["thought"],
                entry["action"],
                1 if all_ok else 0,
                msg,
                _utc_now_iso(),
            ),
        )
        # Keep recent_events bounded
        self._conn.execute(
            """
            DELETE FROM recent_events
            WHERE id NOT IN (SELECT id FROM recent_events ORDER BY id DESC LIMIT 100)
            """
        )
        if plan_note:
            self.add_note(plan_note, day_index=day_index)
        else:
            self._conn.commit()

        if self._log_file is not None:
            record = {
                "ts": _utc_now_iso(),
                "step": step,
                "day": day_index,
                "date": date_str,
                "scene": scene,
                "storeState": store.get("storeState"),
                "cash": store.get("cash"),
                "rentValue": store.get("rentValue"),
                "dayUntilRent": store.get("dayUntilRent"),
                "client": client.get("displayName") if isinstance(client, dict) else None,
                "stateHash": state_hash,
                "source": source,
                "thought": thought,
                "planNote": plan_note,
                "actions": actions,
                "results": results,
            }
            self._log_file.write(json.dumps(record, ensure_ascii=False) + "\n")
            self._log_file.flush()

    def get_build_plan(self) -> str:
        """Return the persistent AI-authored cross-day build/strategy plan (empty string if unset)."""
        row = self._conn.execute("SELECT value FROM meta WHERE key = 'build_plan'").fetchone()
        return str(row["value"]) if row is not None else ""

    def set_build_plan(self, text: str) -> None:
        """Persist the AI-authored multi-day build/strategy plan in the SQLite meta table."""
        cleaned = (text or "").strip()
        if not cleaned:
            return
        self._conn.execute(
            """
            INSERT INTO meta (key, value, updated_at) VALUES ('build_plan', ?, ?)
            ON CONFLICT(key) DO UPDATE SET value = excluded.value, updated_at = excluded.updated_at
            """,
            (cleaned[:1200], _utc_now_iso()),
        )
        self._conn.commit()

    def build_prompt_summary(self, *, max_notes: int = 6, max_recent: int = 6) -> dict[str, Any]:
        """Return compact persistent memory summary suitable for LLM prompt context."""
        summary: dict[str, Any] = {
            "recentLedger": self.get_recent_ledger(limit=4),
            "strategicNotes": self.get_recent_notes(limit=max_notes),
            "learnedItemPrices": self.get_top_item_stats(limit=8),
            "recentActions": list(self.recent_buffer)[-max_recent:],
        }
        plan = self.get_build_plan()
        if plan:
            summary["buildPlan"] = plan
        return summary
