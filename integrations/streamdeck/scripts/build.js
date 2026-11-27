import { build } from 'esbuild';
import { mkdir, writeFile, readFile, cp } from 'node:fs/promises';
import { resolve, join } from 'node:path';
import { actions } from '../src/state.js';

const root = resolve(import.meta.dirname, '..');
const output = join(root, 'com.cultostudio.control.sdPlugin');
await mkdir(join(output, 'bin'), { recursive: true });
await mkdir(join(output, 'imgs'), { recursive: true });
await cp(join(root, 'ui'), join(output, 'ui'), { recursive: true });
await writeFile(join(output, 'package.json'), JSON.stringify({ type: 'module' }));
const licenses = [];
for (const dependency of ['@elgato/streamdeck', '@elgato/schemas', '@elgato/utils', 'ws', 'zod'])
  licenses.push(`${dependency}\n${await readFile(join(root, 'node_modules', dependency, 'LICENSE'), 'utf8')}`);
await writeFile(join(output, 'THIRD-PARTY-NOTICES.txt'), licenses.join('\n\n---\n\n'));
await build({ entryPoints: [join(root, 'src/plugin.js')], outfile: join(output, 'bin/plugin.js'), bundle: true, platform: 'node', target: 'node24', format: 'esm', banner: { js: "import { createRequire } from 'node:module'; const require = createRequire(import.meta.url);" } });
const svg = '<svg xmlns="http://www.w3.org/2000/svg" width="144" height="144" viewBox="0 0 144 144"><rect x="6" y="6" width="132" height="132" rx="24" fill="#193b60"/><path d="M58 38h28v22h22v26H86v24H58V86H36V60h22z" fill="#ffffff"/></svg>';
await writeFile(join(output, 'imgs/action.svg'), svg);
const paths = {
  project: 'M52 28v72l56-36z M28 112h88',
  previous: 'M100 28v80L44 68z M28 28v80', next: 'M44 28v80l56-40z M116 28v80',
  background: 'M28 100l28-40 24 24 18-20 22 36z M94 36h1',
  blackout: 'M30 30h84v84H30z', pause: 'M48 28v84 M96 28v84',
  restart: 'M38 52a42 42 0 1 1-4 42 M38 24v28h28',
  'volume-down': 'M60 36L36 56H20v32h16l24 20z M84 72h40',
  'volume-up': 'M60 36L36 56H20v32h16l24 20z M84 72h40 M104 52v40',
  'return-media': 'M54 28L26 56l28 28 M26 56h60a26 26 0 0 1 0 52',
  scene: 'M26 38h68v68H26z M50 18h68v68',
  'order-item': 'M24 36h4 M48 36h72 M24 72h4 M48 72h72 M24 108h4 M48 108h72'
};
for (const [kind, path] of Object.entries(paths)) {
  await writeFile(join(output, `imgs/${kind}.svg`), `<svg xmlns="http://www.w3.org/2000/svg" width="144" height="144" viewBox="0 0 144 144"><path d="${path}" fill="none" stroke="#ffffff" stroke-width="9" stroke-linecap="round" stroke-linejoin="round"/></svg>`);
}
// Reuse the same native-rendered CultoPro logo as the desktop application.
for (const [name, size] of [['plugin', 256], ['plugin@2x', 512], ['category', 28], ['category@2x', 56]])
  await cp(join(root, 'assets', `CultoPro-${size}.png`), join(output, `imgs/${name}.png`));
const manifest = {
  $schema: 'https://schemas.elgato.com/streamdeck/plugins/manifest.json',
  Actions: Object.entries(actions).map(([kind, [name]]) => ({ UUID: `com.cultostudio.control.${kind}`, Name: name, Icon: `imgs/${kind}`, Controllers: ['Keypad'], SupportedInMultiActions: false, UserTitleEnabled: false, States: [{ Image: `imgs/${kind}`, TitleAlignment: 'bottom', FontSize: 11 }], Tooltip: `${name} en CultoPro`, PropertyInspectorPath: 'ui/inspector.html' })),
  Author: 'CultoPro', Name: 'CultoPro', Description: 'Control nativo local de proyección, escenas y orden del culto.', Category: 'CultoPro', CategoryIcon: 'imgs/category', Icon: 'imgs/plugin',
  CodePath: 'bin/plugin.js', UUID: 'com.cultostudio.control', Version: '1.0.0.0', SDKVersion: 2,
  Nodejs: { Version: '24' }, OS: [{ Platform: 'windows', MinimumVersion: '10' }], Software: { MinimumVersion: '7.1' }
};
await writeFile(join(output, 'manifest.json'), JSON.stringify(manifest, null, 2) + '\n');
console.log(`Built ${output}`);
