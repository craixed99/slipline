import { Game } from './game/Game';
import { Input } from './input/Input';
import { UI } from './ui/UI';
import { load } from './storage';
import { AutoPilot } from './game/AutoPilot';

/** Boot: create input, game and UI, then run the render loop. */
const data = load();
const canvas = document.getElementById('game') as HTMLCanvasElement;
const input = new Input(document.getElementById('touch')!, document.getElementById('tl')!, document.getElementById('tr')!);
input.setDriftButton(document.getElementById('btn-drift')!);
const game = new Game(canvas, input, data.settings.quality);
const ui = new UI(game, data);
ui.menu();

// iOS: keep the page from rubber-banding / zooming
document.addEventListener('gesturestart', e => e.preventDefault());
document.addEventListener('touchmove', e => { if (e.touches.length > 1 || game.state === 'play') e.preventDefault(); }, { passive: false });
window.addEventListener('resize', () => game.resize());
window.addEventListener('orientationchange', () => setTimeout(() => game.resize(), 200));

let last = performance.now();
function loop(now: number) {
  const dt = (now - last) / 1000;
  last = now;
  game.frame(dt);
  requestAnimationFrame(loop);
}
requestAnimationFrame(loop);

// expose for automated tests / debugging
(window as any).__slipline = { game, input, ui, data, AutoPilot };
