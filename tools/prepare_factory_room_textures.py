"""Convert factory-room ORM textures to URP maps. Requires Pillow.
Run from any directory: python3 tools/prepare_factory_room_textures.py.
Original textures remain unchanged.
"""
from pathlib import Path
from PIL import Image, ImageOps

root = Path(__file__).resolve().parents[1] / 'Assets/Models/pokoj'
out = root / 'textures_unity'
out.mkdir(exist_ok=True)
for path in (root / 'textures_2k').glob('*_ORM.png'):
    with Image.open(path) as source:
        occlusion, roughness, metallic = source.convert('RGB').split()
    zero = Image.new('L', metallic.size, 0)
    Image.merge('RGBA', (metallic, zero, zero, ImageOps.invert(roughness))).save(
        out / (path.stem.replace('_ORM', '_MetallicSmoothness') + '.png'))
    Image.merge('RGB', (occlusion, occlusion, occlusion)).save(
        out / (path.stem.replace('_ORM', '_Occlusion') + '.png'))
