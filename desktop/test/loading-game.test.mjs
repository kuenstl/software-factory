// REQ-017 AC12: the start page's factory scene. Its rules draw nothing, so they run here. Run with `npm test`.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import '../dist/loading-game.js';

const { createGame, step, jump, hits, ROBOT } = globalThis.loadingGame;

/** A repeatable random source, so a run is the same each time. */
function seeded(seed) {
  let s = seed;
  return () => {
    s = (s * 1664525 + 1013904223) % 4294967296;
    return s / 4294967296;
  };
}

const run = (game, seconds) => {
  for (let t = 0; t < seconds; t += 1 / 60) step(game, 1 / 60);
  return game;
};

test('step_WhenNobodyPlays_ShouldClearEveryObstacleForTwoMinutes', () => {
  for (const seed of [1, 2, 3, 42, 2026]) {
    const game = run(createGame(seeded(seed)), 120);
    assert.equal(game.over, false, `seed ${seed}`);
    assert.ok(game.score > 0);
  }
});

test('step_WhenSomeonePlaysAndNeverJumps_ShouldEndTheRunAtACrate', () => {
  const game = createGame(seeded(7), false);
  run(game, 10);
  assert.equal(game.over, true);
  assert.equal(game.best, Math.floor(game.score));
});

test('jump_WhenOnTheBelt_ShouldLeaveItAndLandAgain', () => {
  const game = jump(createGame(seeded(1), false));
  step(game, 0.05);
  assert.ok(game.y > 0);
  run(game, 1);
  assert.equal(game.y, 0);
  assert.equal(game.vy, 0);
});

test('jump_WhenInTheAir_ShouldNotJumpAgain', () => {
  const game = jump(createGame(seeded(1), false));
  step(game, 0.05);
  const vy = game.vy;
  jump(game);
  assert.equal(game.vy, vy);
});

test('jump_WhenTheRunIsOver_ShouldStartANewRunAndKeepTheBest', () => {
  const game = run(createGame(seeded(7), false), 10);
  const best = game.best;
  jump(game);
  assert.equal(game.over, false);
  assert.equal(game.auto, false);
  assert.equal(game.score, 0);
  assert.deepEqual(game.obstacles, []);
  assert.equal(game.best, best);
});

test('hits_WhenTheRobotIsAboveOrBesideACrate_ShouldNotHit', () => {
  const crate = { kind: 'crate', width: 22, height: 22, x: ROBOT.x };
  assert.equal(hits({ y: 0 }, crate), true);
  assert.equal(hits({ y: 30 }, crate), false);
  assert.equal(hits({ y: 0 }, { ...crate, x: ROBOT.x + ROBOT.width + 1 }), false);
  assert.equal(hits({ y: 0 }, { ...crate, x: ROBOT.x - crate.width - 1 }), false);
});

test('step_WhenTheWindowWasHidden_ShouldMoveOnAtMostOneShortStep', () => {
  const game = createGame(seeded(1));
  step(game, 30);
  assert.ok(game.time <= 0.05);
});
