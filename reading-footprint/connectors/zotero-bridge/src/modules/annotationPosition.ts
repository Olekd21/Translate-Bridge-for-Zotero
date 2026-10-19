import type { GeometryMatch } from "./pdfGeometry";

export class AnnotationPositionConflict extends Error {
  constructor() {
    super("这条批注原来的位置与当前选区不同，已阻止覆盖。请刷新网页后重新选择当前句子；原批注未移动。");
    this.name = "AnnotationPositionConflict";
  }
}

// Updating a note may change its comment/color, never move a previous quote
// to an identically worded passage elsewhere. Allow only rounding noise.
export function sameAnnotationPosition(raw: string, match: GeometryMatch) {
  try {
    const position = JSON.parse(raw);
    const equalRects = (a: unknown, b: unknown) => Array.isArray(a) && Array.isArray(b) &&
      a.length === b.length && a.every((rect, i) => Array.isArray(rect) && rect.length === 4 &&
        Array.isArray(b[i]) && b[i].length === 4 && rect.every((n, j) =>
          Number.isFinite(n) && Number.isFinite(b[i][j]) && Math.abs(n-b[i][j]) <= 0.001));
    return Number.isInteger(position.pageIndex) && position.pageIndex === match.pageIndex &&
      Boolean(match.rects?.length) && equalRects(position.rects,match.rects) &&
      equalRects(position.nextPageRects || [],match.nextPageRects || []);
  } catch { return false; }
}
