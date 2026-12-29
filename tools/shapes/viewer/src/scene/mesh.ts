import * as THREE from "three";
import { api, type Quad } from "../api";

/** The uv of a quad's four corners: the face rect's corners turned by the face rotation, as the renderer does. */
export function cornerUvs(
  uv: [number, number, number, number],
  rotation: number,
): [number, number][] {
  const [u1, v1, u2, v2] = uv;
  const base: [number, number][] = [
    [u2, v2],
    [u2, v1],
    [u1, v1],
    [u1, v2],
  ];
  const k = (((Math.trunc(rotation / 90) % 4) + 4) % 4) as number;
  return [0, 1, 2, 3].map((i) => base[(i + k) % 4]);
}

const textures = new Map<string, THREE.Texture>();
const waiting = new Map<string, Set<THREE.MeshBasicMaterial>>();

function paint(mat: THREE.MeshBasicMaterial, t: THREE.Texture): void {
  mat.map = t;
  mat.color.set(0xffffff);
  mat.needsUpdate = true;
}

/** Puts the texture of a key on a material now, or when it has loaded; every material waiting for the key gets it. */
function applyTexture(
  key: string,
  mat: THREE.MeshBasicMaterial,
  done: () => void,
): void {
  const have = textures.get(key);
  if (have) {
    paint(mat, have);
    return;
  }
  const pending = waiting.get(key);
  if (pending) {
    pending.add(mat);
    return;
  }
  waiting.set(key, new Set([mat]));
  new THREE.TextureLoader().load(
    api.textureUrl(key),
    (t) => {
      t.flipY = false;
      t.magFilter = THREE.NearestFilter;
      t.colorSpace = THREE.SRGBColorSpace;
      textures.set(key, t);
      for (const m of waiting.get(key) ?? []) paint(m, t);
      waiting.delete(key);
      done();
    },
    undefined,
    () => waiting.delete(key),
  );
}

/** The textured mesh of a stage's quads, one geometry per texture value. */
export function buildMesh(quads: Quad[], done: () => void): THREE.Group {
  const byTexture = new Map<string, Quad[]>();
  for (const q of quads) {
    const list = byTexture.get(q.texture) ?? [];
    list.push(q);
    byTexture.set(q.texture, list);
  }
  const group = new THREE.Group();
  for (const [key, list] of byTexture) {
    const pos: number[] = [];
    const uvs: number[] = [];
    const idx: number[] = [];
    for (const q of list) {
      const at = pos.length / 3;
      const uv = cornerUvs(q.uv, q.rotation);
      q.points.forEach((p, i) => {
        pos.push(...p);
        uvs.push(...uv[i]);
      });
      idx.push(at, at + 1, at + 2, at, at + 2, at + 3);
    }
    const g = new THREE.BufferGeometry();
    g.setAttribute("position", new THREE.Float32BufferAttribute(pos, 3));
    g.setAttribute("uv", new THREE.Float32BufferAttribute(uvs, 2));
    g.setIndex(idx);
    g.computeVertexNormals();
    const mat = new THREE.MeshBasicMaterial({
      color: 0x8a8a8a,
      side: THREE.FrontSide,
    });
    applyTexture(key, mat, done);
    group.add(new THREE.Mesh(g, mat));
  }
  return group;
}
