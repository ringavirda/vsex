/**
 * The face value a drag sets, in whole sixteenths of the cell.
 * @param start the face value when the drag began.
 * @param delta the pointer's screen movement since then, in pixels.
 * @param axis the screen vector, in pixels, of one sixteenth along the face's axis (positive toward max).
 * @returns the start moved by the nearest whole sixteenth of the movement along the axis.
 */
export function dragValue(
  start: number,
  delta: [number, number],
  axis: [number, number],
): number {
  return start + dragSteps(delta, axis);
}

/**
 * The whole sixteenths a drag has moved along an axis.
 * @param delta the pointer's screen movement since the drag began, in pixels.
 * @param axis the screen vector, in pixels, of one sixteenth along the axis.
 * @returns the movement projected on the axis, rounded; 0 for an axis with no length on screen.
 */
export function dragSteps(
  delta: [number, number],
  axis: [number, number],
): number {
  const len2 = axis[0] * axis[0] + axis[1] * axis[1];
  if (len2 === 0) return 0;
  return Math.round((delta[0] * axis[0] + delta[1] * axis[1]) / len2) || 0;
}
