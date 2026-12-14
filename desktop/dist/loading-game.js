// The start page's factory scene while the backend starts (REQ-017 AC12): a small robot runs a
// conveyor belt in front of a factory and jumps the crates and gears that come along. It plays
// itself until someone presses Space, ↑ or clicks the scene; then they jump, and a crate they hit
// ends the run until the next jump. The rules (`createGame`, `step`, `jump`, `hits`) draw nothing,
// so desktop/test/loading-game.test.mjs tests them with `node --test`; `startLoadingScene` draws.
'use strict';

(function (root) {
  // The scene in its own units: 600 wide, 150 high, the belt's top at FLOOR.
  const WIDTH = 600;
  const FLOOR = 120;
  const ROBOT = { x: 60, width: 26, height: 30 };
  const GRAVITY = 2200; // units per second²
  const JUMP = 720; // units per second, upwards
  const START_SPEED = 260;
  const MAX_SPEED = 560;
  const KINDS = [
    { kind: 'crate', width: 22, height: 22 },
    { kind: 'crates', width: 44, height: 22 },
    { kind: 'tall', width: 22, height: 40 },
    { kind: 'gear', width: 26, height: 26 },
  ];

  /** A new run: the robot on the belt, no obstacles, `auto` while nobody has played. */
  function createGame(random = Math.random, auto = true) {
    return { random, auto, over: false, time: 0, score: 0, best: 0, speed: START_SPEED, y: 0, vy: 0, obstacles: [], nextIn: 1.2 };
  }

  const onBelt = (game) => game.y === 0;

  /** Jumps when the robot stands on the belt; after a crash it starts a new run instead. */
  function jump(game) {
    if (game.over) {
      const best = Math.max(game.best, Math.floor(game.score));
      Object.assign(game, createGame(game.random, false), { best });
      return game;
    }
    if (onBelt(game)) game.vy = JUMP;
    return game;
  }

  /** Whether the robot touches an obstacle; a few units of slack on each side keep it fair. */
  function hits(game, obstacle) {
    const slack = 4;
    const robotLeft = ROBOT.x + slack;
    const robotRight = ROBOT.x + ROBOT.width - slack;
    const robotBottom = game.y + slack; // height above the belt
    return robotRight > obstacle.x + slack && robotLeft < obstacle.x + obstacle.width - slack && robotBottom < obstacle.height - slack;
  }

  /** In auto play: jump when the next obstacle is close enough to clear it at this speed. */
  function wantsJump(game) {
    const next = game.obstacles.find((o) => o.x + o.width > ROBOT.x);
    if (!next) return false;
    const gap = next.x - (ROBOT.x + ROBOT.width);
    return gap > 0 && gap < game.speed * 0.2;
  }

  /** Moves the scene on by `seconds`: the robot falls, obstacles roll in and out, a hit ends the run. */
  function step(game, seconds) {
    if (game.over) return game;
    const dt = Math.min(seconds, 0.05); // a hidden window's long pause is no leap
    game.time += dt;
    game.speed = Math.min(MAX_SPEED, START_SPEED + game.time * 6);
    game.score += dt * game.speed * 0.05;

    if (game.auto && onBelt(game) && wantsJump(game)) game.vy = JUMP;
    game.y = Math.max(0, game.y + game.vy * dt);
    game.vy = game.y === 0 ? 0 : game.vy - GRAVITY * dt;

    for (const o of game.obstacles) o.x -= game.speed * dt;
    game.obstacles = game.obstacles.filter((o) => o.x + o.width > -10);

    game.nextIn -= dt;
    if (game.nextIn <= 0) {
      const shape = KINDS[Math.floor(game.random() * KINDS.length) % KINDS.length];
      game.obstacles.push({ ...shape, x: WIDTH + 10 });
      game.nextIn = 0.9 + game.random() * 1.1;
    }

    if (game.obstacles.some((o) => hits(game, o))) {
      game.over = true;
      game.best = Math.max(game.best, Math.floor(game.score));
    }
    return game;
  }

  // --- Drawing: DESIGN.md's colours, light and dark. ---

  function palette() {
    const dark = root.matchMedia && root.matchMedia('(prefers-color-scheme: dark)').matches;
    return dark
      ? { ink: '#e6ebe8', muted: '#9da8a2', faint: '#35403b', green: '#8fd0ae', soft: '#17291f', belt: '#252e2a', body: '#2f7a58' }
      : { ink: '#121a16', muted: '#5a6560', faint: '#c8d0cc', green: '#1f4d3a', soft: '#e6f0ea', belt: '#e1e6e3', body: '#1f4d3a' };
  }

  function gear(ctx, cx, cy, r, turn, color) {
    ctx.save();
    ctx.translate(cx, cy);
    ctx.rotate(turn);
    ctx.fillStyle = color;
    for (let i = 0; i < 8; i++) {
      ctx.rotate(Math.PI / 4);
      ctx.fillRect(-r * 0.18, -r * 1.25, r * 0.36, r * 0.5);
    }
    ctx.beginPath();
    ctx.arc(0, 0, r, 0, Math.PI * 2);
    ctx.fill();
    ctx.globalCompositeOperation = 'destination-out';
    ctx.beginPath();
    ctx.arc(0, 0, r * 0.4, 0, Math.PI * 2);
    ctx.fill();
    ctx.restore();
  }

  function factory(ctx, c, t, offset) {
    // The building far behind, moving slowly; smoke rises from its chimneys.
    const x = 380 - ((offset * 0.15) % 900);
    for (const shift of [0, 900]) {
      const bx = x + shift;
      ctx.fillStyle = c.soft;
      ctx.beginPath();
      ctx.moveTo(bx, FLOOR);
      ctx.lineTo(bx, 70);
      for (let i = 0; i < 4; i++) {
        ctx.lineTo(bx + i * 40 + 20, 54);
        ctx.lineTo(bx + i * 40 + 40, 70);
      }
      ctx.lineTo(bx + 160, FLOOR);
      ctx.fill();
      ctx.fillRect(bx + 120, 26, 12, 50);
      ctx.fillRect(bx + 140, 38, 10, 40);
      for (let i = 0; i < 4; i++) {
        const life = (t * 0.5 + i / 4) % 1;
        ctx.globalAlpha = 0.6 * (1 - life);
        ctx.fillStyle = c.faint;
        ctx.beginPath();
        ctx.arc(bx + 126 + life * 14, 22 - life * 30, 4 + life * 7, 0, Math.PI * 2);
        ctx.fill();
      }
      ctx.globalAlpha = 1;
      gear(ctx, bx + 40, 92, 9, t * 1.5, c.faint);
      gear(ctx, bx + 58, 100, 6, -t * 2.2, c.faint);
    }
  }

  function belt(ctx, c, offset) {
    ctx.fillStyle = c.belt;
    ctx.fillRect(0, FLOOR, WIDTH, 8);
    ctx.fillStyle = c.faint;
    const dash = 24;
    for (let x = -(offset % dash); x < WIDTH; x += dash) ctx.fillRect(x, FLOOR + 3, 12, 2);
    for (let x = 12 - ((offset * 1) % 48); x < WIDTH; x += 48) {
      ctx.beginPath();
      ctx.arc(x, FLOOR + 16, 5, 0, Math.PI * 2);
      ctx.fill();
    }
  }

  function robot(ctx, c, game, t) {
    const top = FLOOR - ROBOT.height - game.y;
    const x = ROBOT.x;
    ctx.fillStyle = c.body;
    ctx.fillRect(x + 11, top - 6, 3, 6); // antenna
    ctx.fillStyle = game.over ? '#b42318' : c.green;
    ctx.beginPath();
    ctx.arc(x + 12.5, top - 7, 2.5, 0, Math.PI * 2);
    ctx.fill();
    ctx.fillStyle = c.body;
    ctx.fillRect(x + 2, top, 22, 14); // head
    ctx.fillRect(x, top + 15, ROBOT.width, 11); // body
    ctx.fillStyle = c.soft;
    if (game.over) {
      ctx.fillRect(x + 14, top + 5, 6, 2);
      ctx.fillRect(x + 16, top + 3, 2, 6);
    } else {
      ctx.fillRect(x + 15, top + 4, 5, 5); // eye
    }
    // Wheels turn on the belt and stand still in the air.
    const turn = onBelt(game) ? t * 12 : 0;
    for (const wx of [x + 6, x + 20]) gear(ctx, wx, top + ROBOT.height - 1, 3.5, turn, c.ink);
  }

  function obstacle(ctx, c, o, t) {
    const top = FLOOR - o.height;
    if (o.kind === 'gear') {
      gear(ctx, o.x + o.width / 2, top + o.height / 2, o.width / 2 - 3, -t * 4, c.muted);
      return;
    }
    const boxes = o.kind === 'crates' ? 2 : 1;
    const w = o.width / boxes;
    for (let i = 0; i < boxes; i++) {
      const bx = o.x + i * w;
      ctx.fillStyle = c.muted;
      ctx.fillRect(bx, top, w - 1, o.height);
      ctx.strokeStyle = c.soft;
      ctx.lineWidth = 1.5;
      ctx.strokeRect(bx + 3, top + 3, w - 7, o.height - 6);
      ctx.beginPath();
      ctx.moveTo(bx + 3, top + 3);
      ctx.lineTo(bx + w - 4, top + o.height - 3);
      ctx.stroke();
    }
  }

  function draw(ctx, game, t, offset) {
    const c = palette();
    ctx.clearRect(0, 0, WIDTH, 150);
    factory(ctx, c, t, offset);
    belt(ctx, c, offset);
    for (const o of game.obstacles) obstacle(ctx, c, o, t);
    robot(ctx, c, game, t);
    ctx.fillStyle = c.muted;
    ctx.font = '12px ui-monospace, "Geist Mono", monospace';
    ctx.textAlign = 'right';
    const shipped = String(Math.floor(game.score)).padStart(5, '0');
    ctx.fillText(game.best ? `best ${String(game.best).padStart(5, '0')}  ${shipped}` : shipped, WIDTH - 8, 18);
    ctx.textAlign = 'center';
    if (game.over) {
      ctx.fillStyle = c.ink;
      ctx.fillText('Crate jam! Press Space to start the line again.', WIDTH / 2, 50);
    } else if (game.auto) {
      ctx.fillText('Press Space to take over while the factory starts.', WIDTH / 2, 50);
    }
  }

  /**
   * Draws the scene into `canvas` and plays it until `stop()`. With reduced motion it draws one
   * still frame and listens to nothing.
   */
  function startLoadingScene(canvas) {
    const ctx = canvas.getContext('2d');
    if (!ctx) return { stop() {} };
    const scale = root.devicePixelRatio || 1;
    canvas.width = WIDTH * scale;
    canvas.height = 150 * scale;
    ctx.scale(scale, scale);
    const game = createGame();
    game.obstacles.push({ ...KINDS[0], x: 260 }, { ...KINDS[3], x: 470 });

    const still = root.matchMedia && root.matchMedia('(prefers-reduced-motion: reduce)').matches;
    if (still) {
      game.auto = false;
      draw(ctx, game, 0, 0);
      return { stop() {} };
    }

    let frame = 0;
    let last = null;
    let offset = 0;
    const tick = (now) => {
      const seconds = last === null ? 0 : (now - last) / 1000;
      last = now;
      if (!game.over) offset += game.speed * Math.min(seconds, 0.05);
      step(game, seconds);
      draw(ctx, game, now / 1000, offset);
      frame = root.requestAnimationFrame(tick);
    };
    frame = root.requestAnimationFrame(tick);

    const play = () => {
      game.auto = false;
      jump(game);
    };
    const onKey = (event) => {
      if (event.code !== 'Space' && event.code !== 'ArrowUp') return;
      if (event.target && event.target.closest && event.target.closest('button')) return; // the title bar's buttons keep Space
      event.preventDefault();
      play();
    };
    root.addEventListener('keydown', onKey);
    canvas.addEventListener('pointerdown', play);
    return {
      stop() {
        root.cancelAnimationFrame(frame);
        root.removeEventListener('keydown', onKey);
        canvas.removeEventListener('pointerdown', play);
      },
    };
  }

  root.loadingGame = { createGame, step, jump, hits, startLoadingScene, ROBOT, FLOOR, WIDTH };
})(globalThis);
