'use strict';
const test = require('node:test');
const assert = require('node:assert/strict');
const { parseCommand, createIdleQuitter } = require('./doorbell');

test('parseCommand reads the command after --doorbell', () => {
  assert.deepEqual(parseCommand(['x.exe', '--doorbell', 'ocr', 'a.png', '1', '2', '3', '4']),
    { cmd: 'ocr', args: ['a.png', '1', '2', '3', '4'] });
});

test('parseCommand returns null without a command', () => {
  assert.equal(parseCommand(['x.exe', '--dev']), null);
  assert.equal(parseCommand(['x.exe', '--doorbell']), null);
  assert.equal(parseCommand(undefined), null);
});

function fakeClock() {
  let t = 0; let tick = null;
  return {
    now: () => t,
    setInterval: (fn) => { tick = fn; return 1; },
    clearInterval: () => { tick = null; },
    advance(min) { for (let i = 0; i < min; i++) { t += 60000; if (tick) tick(); } },
  };
}

test('idle quitter quits only after the idle time and only when idle', () => {
  const c = fakeClock(); let quits = 0; let idle = true;
  const q = createIdleQuitter({ minutes: 10, isIdle: () => idle, quit: () => { quits++; }, now: c.now, setInterval: c.setInterval, clearInterval: c.clearInterval });
  q.start();
  c.advance(9); assert.equal(quits, 0);
  idle = false; c.advance(3); assert.equal(quits, 0);
  idle = true; c.advance(1); assert.equal(quits, 1);
  c.advance(5); assert.equal(quits, 1, 'quits once');
});

test('touch restarts the idle timer', () => {
  const c = fakeClock(); let quits = 0;
  const q = createIdleQuitter({ minutes: 10, isIdle: () => true, quit: () => { quits++; }, now: c.now, setInterval: c.setInterval, clearInterval: c.clearInterval });
  q.start();
  c.advance(8); q.touch(); c.advance(8); assert.equal(quits, 0);
  c.advance(3); assert.equal(quits, 1);
});
