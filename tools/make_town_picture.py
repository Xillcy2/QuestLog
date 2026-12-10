"""Writes QuestLogTownMap.png: the 8 x 8 white picture the town plan stretches, turns and tints for every building shape.
The game finds it by name in the mod's folder (its asset lookup indexes enabled mod folders), so the name must stay unique."""
import os
from PIL import Image
path = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "QuestLogTownMap.png")
Image.new("RGBA", (8, 8), (255, 255, 255, 255)).save(path)
print("wrote", os.path.normpath(path))
