import * as fs from 'fs';
import * as os from 'os';
import * as path from 'path';
import { afterEach, beforeEach, describe, expect, it } from 'vitest';
import { MachineCredentialLock } from '@baizor/gamedev-cli-core';
import { ForwardingLock } from '../src/utils/cloud-credentials.js';

class TestLock extends ForwardingLock {
  constructor(private readonly directory: string) {
    super(directory);
  }

  override async withLock<T>(fn: () => T | Promise<T>): Promise<T> {
    const lock = new MachineCredentialLock(this.directory);
    await lock.acquire();
    return this.hold(lock, fn);
  }
}

describe('ForwardingLock', () => {
  let directory: string;
  let lock: TestLock;
  beforeEach(() => {
    directory = fs.mkdtempSync(path.join(os.tmpdir(), 'forwarding-lock-'));
    lock = new TestLock(directory);
  });
  afterEach(() => fs.rmSync(directory, { recursive: true, force: true }));

  // What cli-core does on `process.exit` while a renewed sign-in is being saved.
  it('refreshes and releases the lock that is held', async () => {
    await lock.withLock(() => {
      fs.utimesSync(lock.lockPath, new Date(0), new Date(0));
      expect(lock.refresh()).toBe(true);
      expect(fs.statSync(lock.lockPath).mtimeMs).toBeGreaterThan(0);
      lock.release();
      expect(fs.existsSync(lock.lockPath)).toBe(false);
    });
    expect(lock.refresh()).toBe(false);
  });

  it('still releases a lock it acquired itself', async () => {
    await lock.acquire();
    lock.release();
    expect(fs.existsSync(lock.lockPath)).toBe(false);
  });
});
