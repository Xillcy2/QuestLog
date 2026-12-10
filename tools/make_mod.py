"""Writes QuestLog.mod: an FCS type-16 header with no records, so Meitou lists the mod."""
import struct, os
def s(t): b = t.encode(); return struct.pack("<i", len(b)) + b
data = struct.pack("<ii", 16, 1) + s("") + s("Quest log tab in the Overview window (code mod)") + s("") + s("") + struct.pack("<ii", 0, 0)
open(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "QuestLog.mod"), "wb").write(data)
print("wrote QuestLog.mod", len(data), "bytes")
