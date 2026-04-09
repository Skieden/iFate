import re
from pathlib import Path

root = Path(__file__).resolve().parents[1]
animus_catalog = root / 'Content' / 'AnimusBookCatalog.cs'
route_catalog = root / 'Content' / 'AnimusEnemyRouteCatalog.cs'

enemy_call_re = re.compile(r'Enemy\(\s*"([^"]+)"\s*,\s*"([^"]+)"', re.IGNORECASE)
route_key_re = re.compile(r'\["(animus_[^\"]+)"\]')

if not animus_catalog.exists():
    print('AnimusBookCatalog.cs not found:', animus_catalog)
    raise SystemExit(1)
if not route_catalog.exists():
    print('AnimusEnemyRouteCatalog.cs not found:', route_catalog)
    raise SystemExit(1)

book_enemy_keys = []
with animus_catalog.open(encoding='utf-8') as f:
    text = f.read()
    for m in enemy_call_re.finditer(text):
        book_key = m.group(1)
        objective_key = m.group(2)
        prog = f"animus_{book_key}_enemy_{objective_key}"
        book_enemy_keys.append(prog)

route_keys = []
with route_catalog.open(encoding='utf-8') as f:
    text = f.read()
    for m in route_key_re.finditer(text):
        route_keys.append(m.group(1))

book_set = set(book_enemy_keys)
route_set = set(route_keys)

missing_in_routes = sorted(list(book_set - route_set))
extra_in_routes = sorted(list(route_set - book_set))

print(f"Found {len(book_enemy_keys)} enemy objectives in AnimusBookCatalog.cs")
print(f"Found {len(route_keys)} route entries in AnimusEnemyRouteCatalog.cs")
print()
if missing_in_routes:
    print('Enemy objectives missing route entries (need to add routes):')
    for k in missing_in_routes:
        print('  ', k)
else:
    print('No missing route entries for enemy objectives.')

print()
if extra_in_routes:
    print('Route entries with no matching enemy objective (or orphaned):')
    for k in extra_in_routes:
        print('  ', k)
else:
    print('No orphaned route entries found.')

# Exit with non-zero if issues found
if missing_in_routes or extra_in_routes:
    raise SystemExit(2)

print('\nAudit passed: enemy objectives and routes are consistent.')
