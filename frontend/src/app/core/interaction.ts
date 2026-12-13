export function secondsRemaining(deadline: string, serverTime: string, elapsedMs: number) {
  return Math.max(0, Math.ceil((Date.parse(deadline) - Date.parse(serverTime) - elapsedMs) / 1000));
}

export function movePriority(items: string[], index: number, delta: number) {
  const target = index + delta;
  if (index < 0 || index >= items.length || target < 0 || target >= items.length) return items;
  const copy = [...items];
  [copy[index], copy[target]] = [copy[target], copy[index]];
  return copy;
}

export async function copyLink(value: string) {
  await navigator.clipboard.writeText(value);
}

export function toggleMultiple(options: readonly {id: string; exclusive?: boolean}[], values: string[], id: string, limit: number) {
  if (values.includes(id)) return values.filter(value => value !== id);
  if (options.find(option => option.id === id)?.exclusive) return [id];
  const substantive = values.filter(value => !options.some(option => option.id === value && option.exclusive));
  return substantive.length < limit ? [...substantive, id] : values;
}
