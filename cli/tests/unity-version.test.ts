import { describe, it, expect } from 'vitest';
import { compareUnityVersions } from '../src/utils/unity-version.js';

describe('compareUnityVersions', () => {
  it.each([
    ['6000.3.0a12', '6000.3.0b1'],
    ['6000.3.0b10', '6000.3.0f1'],
    ['6000.3.0b10', '6000.3.0c1'],
    ['2022.3.0f10', '2022.3.0p1'],
    ['2022.3.0c10', '2022.3.0p1'],
    ['2022.3.0p10', '2022.3.0x1'],
    ['6000.3.0b2', '6000.3.0b10'],
    ['6000.3.0f2', '6000.3.0f10'],
    ['6000.3.9f1', '6000.3.10f1'],
    ['6000.3.0f10', '6000.3.1a1'],
    ['6000.3.0f10', '6000.4.0a1'],
    ['2022.3.62f3', '6000.0.0a1'],
  ])('orders %s before %s, including in reverse', (older, newer) => {
    expect(compareUnityVersions(older, newer)).toBeLessThan(0);
    expect(compareUnityVersions(newer, older)).toBeGreaterThan(0);
  });

  it.each(['6000.3.0f1', '6000.3.0b10', '2022.3.62f3'])(
    'compares %s equal to itself', version => {
      expect(compareUnityVersions(version, version)).toBe(0);
    },
  );

  it('treats China and final as the same release channel', () => {
    expect(compareUnityVersions('6000.3.0c1', '6000.3.0f1')).toBe(0);
    expect(compareUnityVersions('6000.3.0f1', '6000.3.0c1')).toBe(0);
  });
});
