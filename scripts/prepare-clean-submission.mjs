#!/usr/bin/env node
import fs from 'node:fs';
import path from 'node:path';

/**
 * Prepares a clean, buildable source submission directory at:
 *   artifacts/submission-staging/ScamGraph-V5-Source
 *
 * Keeps all required source, migrations, runtime fixtures, tests (including the 2 evaluation/results_v5 files
 * referenced by ProductCompletionUnitTests), README, and core disclosures while stripping build artifacts,
 * node_modules, secrets (.env), bulky benchmark logs, and superseded dev docs.
 */

const repoRoot = process.cwd();
const stageRoot = path.resolve(repoRoot, 'artifacts/submission-staging/ScamGraph-V5-Source');

const EXCLUDED_DIRS = new Set([
  '.git',
  'bin',
  'obj',
  'node_modules',
  'dist',
  'wwwroot',
  'TestResults',
  'playwright-report',
  'test-results',
  '.vs',
  '.idea',
  'artifacts',
  'pgdata',
]);

function shouldExcludeFile(name) {
  if (name === '.env') return true;
  if (name.startsWith('.env.') && name !== '.env.example') return true;
  if (name === 'appsettings.Local.json' || name === 'appsettings.Production.local.json') return true;
  if (name.endsWith('.db') || name.endsWith('.db-shm') || name.endsWith('.db-wal') || name.endsWith('.sqlite') || name.endsWith('.tsbuildinfo')) {
    return true;
  }
  return false;
}

function copyFileClean(relPath) {
  const src = path.resolve(repoRoot, relPath);
  if (!fs.existsSync(src)) {
    throw new Error(`Missing required submission file: ${relPath}`);
  }
  const dest = path.resolve(stageRoot, relPath);
  fs.mkdirSync(path.dirname(dest), { recursive: true });
  fs.copyFileSync(src, dest);
}

function copyDirFiltered(relDir) {
  const srcDir = path.resolve(repoRoot, relDir);
  if (!fs.existsSync(srcDir)) {
    throw new Error(`Missing required submission directory: ${relDir}`);
  }
  const destDir = path.resolve(stageRoot, relDir);
  fs.mkdirSync(destDir, { recursive: true });

  for (const entry of fs.readdirSync(srcDir, { withFileTypes: true })) {
    if (entry.isDirectory()) {
      if (EXCLUDED_DIRS.has(entry.name)) continue;
      copyDirFiltered(path.join(relDir, entry.name));
    } else if (entry.isFile()) {
      if (shouldExcludeFile(entry.name)) continue;
      copyFileClean(path.join(relDir, entry.name));
    }
  }
}

fs.rmSync(stageRoot, { recursive: true, force: true });
fs.mkdirSync(stageRoot, { recursive: true });

const rootFiles = [
  'ScamGraph.sln',
  'Dockerfile',
  'docker-compose.yml',
  '.dockerignore',
  '.gitignore',
  '.env.example',
  'render.yaml',
  'README.md',
  'IMPLEMENT.md',
  'IMPLEMENT_V5.md',
];
for (const file of rootFiles) {
  copyFileClean(file);
}

copyDirFiltered('src');
copyDirFiltered('tests');
copyDirFiltered('evaluation/runner');
copyDirFiltered('evaluation/data');
copyDirFiltered('evaluation/results');

// Preserve ONLY the 2 validation artifacts referenced by ProductCompletionUnitTests
copyFileClean('evaluation/results_v5/support_cache_v5.json');
copyFileClean('evaluation/results_v5/disc-v5-20261129-132544-validation-live/checkpoint_discovery_analyses.jsonl');

const essentialScripts = [
  'scripts/build-guided-demo-fixture.mjs',
  'scripts/multimodal-gateway-smoke.mjs',
  'scripts/v5-final-public-acceptance.mjs',
  'scripts/prepare-clean-submission.mjs',
];
for (const s of essentialScripts) {
  copyFileClean(s);
}

const essentialDocs = [
  'docs/API.md',
  'docs/DECISIONS.md',
  'docs/DEMO.md',
  'docs/THIRD_PARTY.md',
  'docs/V5_PUBLIC_DEMO_GUIDE.md',
  'docs/V5_PRODUCT_COMPLETION_REPORT.md',
  'docs/RELEASE_CHECKLIST.md',
  'docs/V5_RELEASE_CHECKLIST.md',
  'docs/TEST_REPORT.md',
  'docs/V5_TEST_REPORT.md',
  'docs/IMPLEMENTATION_LOG.md',
  'docs/evidence/m6-gateway-multimodal-smoke.sanitized.json',
];
for (const d of essentialDocs) {
  copyFileClean(d);
}

console.log(`Prepared clean submission staging directory at: ${stageRoot}`);
