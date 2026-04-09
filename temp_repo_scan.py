import pathlib
import sys
cs_files = list(root.rglob("*.cs"))
print("Python executable:", sys.executable)
print("Python version:", sys.version.split()[0])
print("Total .cs files:", len(cs_files))
counts = []
todo_counts = []
for p in cs_files:
    text = p.read_text(encoding="utf-8", errors="replace")
    counts.append((text.count("\n") + 1, p.stat().st_size, str(p)))
    todo_counts.append((text.count("TODO"), str(p)))
counts.sort(reverse=True)
print("\nTop 25 largest .cs files by line count:")
for lines,size,path in counts[:25]:
    print(f"{lines:6d} lines | {size:8d} bytes | {path}")
print("\nTop 20 TODO counts:")
todo_counts = [x for x in todo_counts if x[0] > 0]
todo_counts.sort(reverse=True)
for cnt,path in todo_counts[:20]:
    print(f"{cnt:3d} TODO | {path}")
