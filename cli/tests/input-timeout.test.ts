import { describe, expect, it } from 'vitest';
import { parsePositiveIntFlagValue } from '../src/utils/input.js';
import { parseTimeoutSeconds } from '../src/commands/close.js';

describe('parsePositiveIntFlagValue', () => {
  it('accepts a plain positive integer', () => {
    expect(parsePositiveIntFlagValue('5000')).toBe(5000);
    expect(parsePositiveIntFlagValue(' 5000 ')).toBe(5000);
  });

  it.each(['5s', '1.5', '1e3', '+5', '0x10', '0', '-5', '', 'banana'])(
    'rejects %j instead of truncating it',
    (raw) => {
      expect(parsePositiveIntFlagValue(raw)).toBeNull();
    },
  );
});

describe('parseTimeoutSeconds strictness', () => {
  it.each(['1e3', '+5', '0x10'])('rejects %j', (raw) => {
    expect(parseTimeoutSeconds(raw)).toBeNull();
  });
});
