// Scans a release's setup on VirusTotal and writes a short result for the website.
// Usage: node virustotal.mjs <file> <version> <output.json>   (VT_API_KEY must be set)
import { createHash } from 'node:crypto';
import { readFileSync, writeFileSync, appendFileSync } from 'node:fs';
import { basename } from 'node:path';

const [file, version, output] = process.argv.slice(2);
const api = process.env.VT_API ?? 'https://www.virustotal.com/api/v3';
const pause = Number(process.env.VT_PAUSE_MS ?? 20000); // the free API allows 4 requests a minute
const wait = ms => new Promise(done => setTimeout(done, ms));

async function call(url, options = {}) {
  for (let attempt = 0; ; attempt++) {
    const reply = await fetch(url, { ...options, headers: { 'x-apikey': process.env.VT_API_KEY, accept: 'application/json', ...options.headers } });
    if (reply.status === 404) return null;
    if (reply.ok) return (await reply.json()).data;
    if ((reply.status === 429 || reply.status >= 500) && attempt < 5) { await wait(pause * 3); continue; }
    throw new Error(`VirusTotal answered ${reply.status} to ${new URL(url).pathname}`);
  }
}

async function finish(id) {
  for (let i = 0; i < 90; i++) {
    await wait(pause);
    if ((await call(`${api}/analyses/${id}`))?.attributes.status === 'completed') return;
  }
  throw new Error('The analysis did not finish in time.');
}

const bytes = readFileSync(file);
const sha256 = createHash('sha256').update(bytes).digest('hex');
let report = await call(`${api}/files/${sha256}`);
if (!report?.attributes.last_analysis_date) {
  const form = new FormData();
  form.append('file', new Blob([bytes]), basename(file));
  const target = await call(`${api}/files/upload_url`);
  // The key is sent along, so it must only go to VirusTotal.
  if (!process.env.VT_API && !/^https:\/\/([a-z0-9-]+\.)*virustotal\.com\//.test(target)) throw new Error('Unexpected upload address.');
  await finish((await call(target, { method: 'POST', body: form })).id);
} else if (Date.now() / 1000 - report.attributes.last_analysis_date > 6 * 86400) {
  await finish((await call(`${api}/files/${sha256}/analyse`, { method: 'POST' })).id);
}
report = await call(`${api}/files/${sha256}`);

const { last_analysis_stats: stats, last_analysis_results: results, last_analysis_date: date } = report.attributes;
const flagged = Object.values(results).filter(r => r.category === 'malicious' || r.category === 'suspicious')
  .map(r => ({ engine: r.engine_name, result: r.result }));
// Engines that timed out or don't read this file type aren't counted, like on VirusTotal's own page.
const engines = stats.malicious + stats.suspicious + stats.undetected + stats.harmless;
if (!engines) throw new Error('No engine returned a result.');
writeFileSync(output, JSON.stringify({ version, sha256, scannedAt: new Date(date * 1000).toISOString(), engines, flagged }, null, 2) + '\n');

const line = `${version}: ${flagged.length} of ${engines} engines flagged the setup. https://www.virustotal.com/gui/file/${sha256}`;
console.log(line, flagged);
if (process.env.GITHUB_STEP_SUMMARY) appendFileSync(process.env.GITHUB_STEP_SUMMARY, `${line}\n\n${flagged.map(f => `- ${f.engine}: ${f.result}`).join('\n')}\n`);
