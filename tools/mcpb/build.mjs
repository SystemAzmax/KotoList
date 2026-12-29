// Claude Desktop の拡張機能（.mcpb）を作る。中身は manifest.json、アイコン、説明だけで、アプリの本体は入れない。
// 使い方（リポジトリのフォルダーから。Node.js が必要。詳しくは docs/BuildGuide.md）:
//   node tools/mcpb/build.mjs         ストア版用  artifacts/mcpb/kotolist.mcpb
//   node tools/mcpb/build.mjs --dev   開発版用    artifacts/mcpb/kotolist-dev.mcpb
import { execSync } from 'node:child_process';
import { copyFileSync, mkdirSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

const MCPB = '@anthropic-ai/mcpb@2.1.2';
const here = dirname(fileURLToPath(import.meta.url));
const root = join(here, '..', '..');
const dev = process.argv.includes('--dev');

const manifest = JSON.parse(readFileSync(join(here, 'manifest.json'), 'utf8'));
if (dev) {
  manifest.name = manifest.server.mcp_config.command = 'kotolist-dev';
  manifest.display_name = 'KotoList (Dev)';
}

const work = mkdtempSync(join(tmpdir(), 'kotolist-mcpb-'));
try {
  writeFileSync(join(work, 'manifest.json'), JSON.stringify(manifest, null, 2));
  copyFileSync(join(root, 'src/KotoList.WinUI/Assets/Square44x44Logo.targetsize-256.png'), join(work, 'icon.png'));
  // manifest の entry_point は必須で、実在するファイルを指す。起動には使われない
  writeFileSync(join(work, 'README.txt'),
    `This extension starts the KotoList app installed on this PC (${manifest.server.mcp_config.command} mcp). It contains no program.\r\n`);

  const out = join(root, 'artifacts', 'mcpb', `${manifest.name}.mcpb`);
  mkdirSync(dirname(out), { recursive: true });
  execSync(`npx -y ${MCPB} validate "${join(work, 'manifest.json')}"`, { stdio: 'inherit' });
  execSync(`npx -y ${MCPB} pack "${work}" "${out}"`, { stdio: 'inherit' });
} finally {
  rmSync(work, { recursive: true, force: true });
}
