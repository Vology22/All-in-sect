"""Bake seated meshes and skeleton weights from the original character GLBs."""

from collections import defaultdict
import json
import math
from pathlib import Path
import struct


ROOT = Path(__file__).resolve().parents[1]
OUTPUT = ROOT / 'project/Assets/Resources/PokerCharacters'

# Hip, knee, shoulder height, shoulder X, elbow X, wrist X, base of the neck.
# These joints follow the geometry of each original mesh.
JOINTS = {
    'ANT_Starter':      (.734, .389, 1.075, .107, .385, .570, 1.089),
    'FLY_OfficeWorker': (.734, .389, 1.075, .107, .385, .570, 1.089),
    'LADYBUG_Nightlife':(.724, .383, 1.070, .107, .385, .570, 1.084),
    'BEETLE_Laborer':   (.624, .329,  .965, .140, .385, .560,  .979),
    'SPIDER_Grandpa':   (.644, .302,  .993, .153, .425, .560, 1.007),
    'WASP_Thug':        (.734, .389, 1.085, .107, .385, .570, 1.099),
    'MANTIS_ClubOwner': (.720, .315, 1.035, .080, .333, .615, 1.100),
}


def load_model(path):
    glb = path.read_bytes()
    json_size = struct.unpack_from('<I', glb, 12)[0]
    model = json.loads(glb[20:20 + json_size])
    data = glb[28 + json_size:]
    primitive, = model['meshes'][0]['primitives']

    def read_accessor(index, layout):
        accessor = model['accessors'][index]
        view = model['bufferViews'][accessor['bufferView']]
        record = struct.Struct('<' + layout)
        start = view.get('byteOffset', 0) + accessor.get('byteOffset', 0)
        stride = view.get('byteStride', record.size)
        return [record.unpack_from(data, start + i * stride) for i in range(accessor['count'])]

    positions = read_accessor(primitive['attributes']['POSITION'], 'fff')
    uv = read_accessor(primitive['attributes']['TEXCOORD_0'], 'ff')
    indices = [index for index, in read_accessor(primitive['indices'], 'H')]
    texture_view = model['bufferViews'][model['images'][0]['bufferView']]
    start = texture_view.get('byteOffset', 0)
    return positions, uv, indices, data[start:start + texture_view['byteLength']]


def blend(a, b, t):
    return tuple(x + (y - x) * t for x, y in zip(a, b))


def bend_leg(y, z, hip=.734, knee=.389):
    angle = math.radians(79)
    cosine, sine = math.cos(angle), math.sin(angle)
    knee_y = hip + (knee - hip) * cosine
    knee_z = (hip - knee) * sine
    if abs(y - knee) < 0.0001:
        return knee_y + z * math.sin(angle / 2), knee_z + z * math.cos(angle / 2)
    if y < knee:
        return knee_y + y - knee, knee_z + z
    # Keep the top ring attached to the torso; lower rings follow the thigh.
    turned = hip + (y - hip) * cosine + z * sine, (hip - y) * sine + z * cosine
    return blend((y, z), turned, min(1, (hip - y) / 0.08))


def arm_point(distance, y, z, origin, direction):
    length = math.sqrt(sum(value * value for value in direction))
    dx, dy, dz = (value / length for value in direction)
    horizontal = math.hypot(dx, dz)
    up = (-dx * dy / horizontal, horizontal, -dz * dy / horizontal)
    across = (-dz / horizontal, 0, dx / horizontal)
    return tuple(base + distance * along + y * upright + z * sideways
                 for base, along, upright, sideways in zip(origin, (dx, dy, dz), up, across))


def pose_vertex(vertex):
    x, y, z = vertex
    if 0.029 < abs(x) < 0.123 and 0 <= y <= 0.73401 and z >= -0.041:
        # Use leg-ring heights to avoid moving the abdomen or torso at the same height.
        if any(abs(y - ring) < 0.0005 for ring in (0, .028, .073, .144, .245, .389, .569, .734)):
            y, z = bend_leg(min(y, .734), z)
    elif abs(x) >= .145 and 1.04 <= y <= 1.11 and abs(z) <= .025:
        side = 1 if x > 0 else -1
        shoulder, elbow = .106, .385
        upper = (.33, -.88, .34)
        forearm = (-.16, .24, .96)
        base = (shoulder, 1.075, 0)
        if abs(x) < elbow:
            x, y, z = arm_point(abs(x) - shoulder, y - base[1], z, base, upper)
        else:
            joint = arm_point(elbow - shoulder, 0, 0, base, upper)
            direction = blend(upper, forearm, .5) if abs(abs(x) - elbow) < .0001 else forearm
            x, y, z = arm_point(abs(x) - elbow, y - base[1], z, joint, direction)
        x *= side
    return x, y, z


def export(name):
    source = ROOT / 'All_In_sect models' / name / f'{name}.glb'
    vertices, uv, indices, texture = load_model(source)
    posed = [pose_vertex(vertex) for vertex in vertices]
    floor = min(y for _, y, _ in posed)
    # OBJ is right-handed like glTF. Unity converts it to its left-handed coordinates.
    lines = [f'o {name}_Seated']
    lines.extend(f'v {x:.6f} {y-floor:.6f} {z:.6f}' for x, y, z in posed)
    lines.extend(f'vt {u:.6f} {1-v:.6f}' for u, v in uv)
    lines.append('s off')
    for start in range(0, len(indices), 3):
        lines.append('f ' + ' '.join(f'{i+1}/{i+1}' for i in indices[start:start + 3]))
    (OUTPUT / f'{name}_Seated.obj').write_text('\n'.join(lines) + '\n', encoding='ascii')
    (OUTPUT / f'{name}_Palette.png').write_bytes(texture)
    export_rig(name, vertices, uv, indices)


def mesh_components(vertices, indices):
    keys = [tuple(round(c, 5) for c in vertex) for vertex in vertices]
    neighbors = defaultdict(set)
    for offset in range(0, len(indices), 3):
        a, b, c = (keys[i] for i in indices[offset:offset + 3])
        neighbors[a].update((b, c))
        neighbors[b].update((a, c))
        neighbors[c].update((a, b))
    components = {}
    pending = set(neighbors)
    while pending:
        component = [pending.pop()]
        for vertex in component:
            for other in neighbors[vertex] & pending:
                pending.remove(other)
                component.append(other)
        bounds = tuple((min(column), max(column)) for column in zip(*component))
        for vertex in component:
            components[vertex] = bounds
    return [components[key] for key in keys]


def export_rig(name, vertices, uv, indices):
    hip, knee, shoulder_y, shoulder, elbow, wrist, neck = JOINTS[name]
    arm_tip = max(abs(x) for x, _, _ in vertices)
    posed, weights = [], []
    for (x, y, z), ((lo_x, hi_x), (lo_y, hi_y), _) in zip(vertices, mesh_components(vertices, indices)):
        arm = (max(abs(lo_x), abs(hi_x)) > arm_tip - .015
               and abs(x) > shoulder - .03
               and (abs(y - shoulder_y) < .055 or abs(x) > .25))
        if arm:
            side = 2 if x > 0 else 5  # Source X is mirrored when converted to Unity.
            ax = abs(x)
            if ax < shoulder + .05:
                bone, other, weight = side, 0, (ax - shoulder + .03) / .08
            elif ax < elbow - .04:
                bone, other, weight = side, side + 1, 1
            elif ax < elbow + .04:
                bone, other, weight = side, side + 1, (elbow + .04 - ax) / .08
            elif ax < wrist - .035:
                bone, other, weight = side + 1, side + 2, 1
            else:
                bone, other, weight = side + 2, side + 1, min(1, (ax - wrist + .035) / .07)
        elif lo_y >= neck - .06:
            bone, other, weight = 1, 0, min(1, max(0, (y - neck + .01) / .10))
        else:
            bone, other, weight = 0, 0, 1
            leg = (lo_x > .01 or hi_x < -.01) and hi_y <= hip + .05 and lo_y < knee + .04
            if leg and y <= hip:
                y, z = bend_leg(y, z, hip, knee)
        posed.append((-x, y, z))
        weights.append((bone, other, weight, arm))

    floor = min(y for _, y, _ in posed)
    height = max(y for _, y, _ in posed) - floor
    path = OUTPUT / f'{name}_Rig.bytes'
    with path.open('wb') as out:
        out.write(struct.pack('<4sII6f', b'PGR1', len(vertices), len(indices),
                              height, neck - floor, shoulder_y - floor, shoulder, elbow, wrist))
        for (x, y, z), (u, v), (bone, other, weight, arm) in zip(posed, uv, weights):
            out.write(struct.pack('<5fBBBf', x, y - floor, z, u, 1-v, bone, other, arm, weight))
        for a, b, c in zip(indices[::3], indices[1::3], indices[2::3]):
            out.write(struct.pack('<3H', a, c, b))


if __name__ == '__main__':
    OUTPUT.mkdir(parents=True, exist_ok=True)
    roster = json.loads((OUTPUT / 'Roster.json').read_text(encoding='utf-8-sig'))
    for character in roster['characters']:
        export(character['model'])
