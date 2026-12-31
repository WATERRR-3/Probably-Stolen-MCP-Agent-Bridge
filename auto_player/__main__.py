"""Allow invoking the auto player via `python -m auto_player`."""

from .runner import main

if __name__ == "__main__":
    raise SystemExit(main())
