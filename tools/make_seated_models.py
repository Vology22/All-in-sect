"""Bake static seating poses and first-person arms from the original GLBs."""

import json
import math
from pathlib import Path
import struct


ROOT = Path(__file__).resolve().parents[1]
OUTPUT = ROOT / 'project/Assets/Resources/PokerCharacters'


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


def bend_leg(y, z):
    hip, knee = 0.734, 0.389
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


def pose_spider_vertex(vertex):
    x, y, z = pose_vertex(vertex)
    if abs(x) >= .145 and .75 <= y <= 1.04 and abs(z) <= .03:
        baseline = .783 if y < .84 else .888 if y < .94 else .993
        upper, forearm = {
            .783: ((.85, -.28, .60), (.30, .05, .95)),
            .888: ((.55, -.36, .76), (.10, -.10, .99)),
            .993: ((.35, -.50, .79), (-.08, -.18, .98)),
        }[baseline]
        side = 1 if x > 0 else -1
        shoulder, elbow = .106, .385
        base = (shoulder, baseline, 0)
        distance = abs(x) - shoulder
        if distance < elbow - shoulder:
            x, y, z = arm_point(distance, y - baseline, z, base, upper)
        else:
            joint = arm_point(elbow - shoulder, 0, 0, base, upper)
            direction = blend(upper, forearm, .5) if abs(distance - (elbow - shoulder)) < .0001 else forearm
            x, y, z = arm_point(distance - (elbow - shoulder), y - baseline, z, joint, direction)
        x *= side
    return x, y, z


def first_person_spider_vertex(vertex):
    x, y, z = vertex
    px, py, pz = pose_spider_vertex(vertex)
    if abs(x) >= .145 and .75 <= y <= 1.04 and abs(z) <= .03:
        baseline = .783 if y < .84 else .888 if y < .94 else .993
        dx, dy, dz = {
            .783: (.06, .097, .091),
            .888: (.036, .057, .026),
            .993: (0, .012, .016),
        }[baseline]
        px += dx if x > 0 else -dx
        py += dy
        pz += dz
    return px, py, pz


def is_spider_arm(indices, positions, start):
    return all(abs(positions[index][0]) >= .145 and .75 <= positions[index][1] <= 1.04
               and abs(positions[index][2]) <= .03 for index in indices[start:start + 3])


def export_obj(name, positions, uv, indices, path, arm_only=False, source_positions=None):
    floor = min(y for _, y, _ in positions)
    selection = source_positions or positions
    used = sorted({index for start in range(0, len(indices), 3)
                   if not arm_only or is_spider_arm(indices, selection, start)
                   for index in indices[start:start + 3]})
    remap = {old: new + 1 for new, old in enumerate(used)}
    lines = [f'o {name}']
    lines.extend(f'v {positions[index][0]:.6f} {positions[index][1]-floor:.6f} {positions[index][2]:.6f}'
                 for index in used)
    lines.extend(f'vt {uv[index][0]:.6f} {1-uv[index][1]:.6f}' for index in used)
    lines.append('s off')
    for start in range(0, len(indices), 3):
        if arm_only and not is_spider_arm(indices, selection, start):
            continue
        lines.append('f ' + ' '.join(f'{remap[index]}/{remap[index]}' for index in indices[start:start + 3]))
    path.write_text('\n'.join(lines) + '\n', encoding='ascii')


def export(name):
    source = ROOT / 'All_In_sect models' / name / f'{name}.glb'
    vertices, uv, indices, texture = load_model(source)
    pose = pose_spider_vertex if name == 'SPIDER_Grandpa' else pose_vertex
    posed = [pose(vertex) for vertex in vertices]
    export_obj(f'{name}_Seated', posed, uv, indices, OUTPUT / f'{name}_Seated.obj')
    if name == 'SPIDER_Grandpa':
        first_person = [first_person_spider_vertex(vertex) for vertex in vertices]
        export_obj(f'{name}_FirstPersonArms', first_person, uv, indices,
                   OUTPUT / f'{name}_FirstPersonArms.obj', arm_only=True, source_positions=vertices)
    (OUTPUT / f'{name}_Palette.png').write_bytes(texture)


if __name__ == '__main__':
    OUTPUT.mkdir(parents=True, exist_ok=True)
    for character in ('ANT_Starter', 'FLY_OfficeWorker', 'SPIDER_Grandpa'):
        export(character)
