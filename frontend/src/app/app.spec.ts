import { describe, expect, it } from 'vitest';
import { query } from './core/api';
import { label } from './core/models';
import { movePriority, secondsRemaining } from './core/interaction';

describe('participant interaction', () => {
  it('bases the countdown on the server deadline and elapsed monotonic time', () => {
    expect(secondsRemaining('2026-12-13T00:00:30Z', '2026-12-13T00:00:00Z', 19_150)).toBe(11);
    expect(secondsRemaining('2026-12-13T00:00:30Z', '2026-12-13T00:00:00Z', 30_001)).toBe(0);
  });

  it('supports keyboard-accessible priority moves with bounded positions', () => {
    const items = ['a', 'b', 'c'];
    expect(movePriority(items, 1, -1)).toEqual(['b', 'a', 'c']);
    expect(movePriority(items, 0, -1)).toBe(items);
    expect(items).toEqual(['a', 'b', 'c']);
  });

  it('encodes filters and formats status labels', () => {
    expect(query({page: 2, term: 'name & title', unused: null})).toBe('?page=2&term=name+%26+title');
    expect(label('ApprovedForReveal')).toBe('Approved For Reveal');
  });
});
