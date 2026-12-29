// The pixel size an image file declares in its header, for the width and height
// attributes that keep a page from jumping while its pictures load.
import { closeSync, openSync, readSync } from "node:fs";

export interface ImageSize {
  width: number;
  height: number;
}

const HEADER_BYTES = 4096;
const PNG_SIGNATURE = 0x89504e47;

function header(file: string): Buffer | null {
  let fd: number;
  try {
    fd = openSync(file, "r");
  } catch {
    return null;
  }
  try {
    const buffer = Buffer.alloc(HEADER_BYTES);
    return buffer.subarray(0, readSync(fd, buffer, 0, HEADER_BYTES, 0));
  } catch {
    return null;
  } finally {
    closeSync(fd);
  }
}

function pngSize(bytes: Buffer): ImageSize | null {
  if (bytes.length < 24 || bytes.readUInt32BE(0) !== PNG_SIGNATURE) return null;
  return { width: bytes.readUInt32BE(16), height: bytes.readUInt32BE(20) };
}

// The three WebP encodings keep the canvas size in different places: VP8X
// (extended, animated) as 24-bit sizes less one, VP8 (lossy) as 14-bit
// sizes, VP8L (lossless) as 14-bit sizes less one packed in one word.
function webpSize(bytes: Buffer): ImageSize | null {
  if (bytes.length < 30 || bytes.toString("latin1", 0, 4) !== "RIFF" || bytes.toString("latin1", 8, 12) !== "WEBP") {
    return null;
  }
  const kind = bytes.toString("latin1", 12, 16);
  if (kind === "VP8X") {
    return { width: bytes.readUIntLE(24, 3) + 1, height: bytes.readUIntLE(27, 3) + 1 };
  }
  if (kind === "VP8 ") {
    return { width: bytes.readUInt16LE(26) & 0x3fff, height: bytes.readUInt16LE(28) & 0x3fff };
  }
  if (kind === "VP8L") {
    const bits = bytes.readUInt32LE(21);
    return { width: (bits & 0x3fff) + 1, height: ((bits >> 14) & 0x3fff) + 1 };
  }
  return null;
}

function svgAttribute(tag: string, name: string): number | null {
  const match = new RegExp(`\\s${name}="\\s*([0-9.]+)(?:px)?\\s*"`).exec(tag);
  return match?.[1] === undefined ? null : Number(match[1]);
}

// The root element's own width and height, else its viewBox.
function svgSize(bytes: Buffer): ImageSize | null {
  const tag = /<svg\b[^>]*>/.exec(bytes.toString("utf8"))?.[0];
  if (tag === undefined) return null;
  const width = svgAttribute(tag, "width");
  const height = svgAttribute(tag, "height");
  if (width !== null && height !== null) return { width, height };
  const box = /\sviewBox="\s*[-0-9.]+[\s,]+[-0-9.]+[\s,]+([0-9.]+)[\s,]+([0-9.]+)\s*"/.exec(tag);
  return box?.[1] === undefined || box[2] === undefined ? null : { width: Number(box[1]), height: Number(box[2]) };
}

/**
 * The size a PNG, WebP or SVG file declares, read from its first 4 KiB.
 *
 * @param file Absolute path of the image.
 * @returns Width and height, in pixels (an SVG's user units), or null for a file that is missing,
 * is another format or declares no positive size.
 */
export function readImageSize(file: string): ImageSize | null {
  const bytes = header(file);
  if (bytes === null) return null;
  const size = pngSize(bytes) ?? webpSize(bytes) ?? svgSize(bytes);
  return size !== null && size.width > 0 && size.height > 0 ? size : null;
}

/**
 * The width and height attributes of an `<img>`, with a leading space; empty for an unknown size.
 */
export function sizeAttributes(size: ImageSize | null | undefined): string {
  return size === null || size === undefined ? "" : ` width="${Math.round(size.width)}" height="${Math.round(size.height)}"`;
}
