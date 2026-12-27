'use strict';

// Rasterizes the flag-icons (MIT) 4x3 SVGs for every country code known to PiaConfig into
// 48x36 PNGs embedded in the desktop app. Run by .github/workflows/make-flags.yml; pinned to
// flag-icons v7.10.0 commit a5c42303493da4afb43613011795c7910e115e0e.

const fs = require('fs');
const path = require('path');
const sharp = require('sharp');

const FLAG_ICONS_COMMIT = 'a5c42303493da4afb43613011795c7910e115e0e';
const ROOT = path.resolve(__dirname, '..', '..');

function countryCodes() {
    const logicPath = path.join(ROOT, 'desktop', 'src', 'PiaConfig', 'MainLogic.cs');
    const text = fs.readFileSync(logicPath, 'utf8');
    const start = text.indexOf('CountryNames = new');
    if (start < 0) throw new Error('CountryNames dictionary not found in MainLogic.cs');
    const blockStart = text.indexOf('{', start);
    const blockEnd = text.indexOf('};', blockStart);
    if (blockStart < 0 || blockEnd < 0) throw new Error('CountryNames dictionary block not found');
    const codes = [...text.slice(blockStart, blockEnd).matchAll(/"([A-Z]{2})"/g)].map(m => m[1]);
    return [...new Set(codes)].sort();
}

async function renderFlag(code, outDir) {
    const url = `https://raw.githubusercontent.com/lipis/flag-icons/${FLAG_ICONS_COMMIT}/flags/4x3/${code.toLowerCase()}.svg`;
    const res = await fetch(url);
    if (!res.ok) throw new Error(`${code}: HTTP ${res.status} for ${url}`);
    const svg = Buffer.from(await res.arrayBuffer());
    const png = await sharp(svg, { density: 300 })
        .resize(48, 36, { fit: 'fill' })
        .png({ compressionLevel: 9 })
        .toBuffer();
    fs.writeFileSync(path.join(outDir, `${code.toUpperCase()}.png`), png);
}

async function renderNeutral(outDir) {
    const svg = Buffer.from(
        '<svg xmlns="http://www.w3.org/2000/svg" width="48" height="36" viewBox="0 0 48 36">' +
        '<rect width="48" height="36" fill="#8D98AD" opacity="0.28"/>' +
        '<circle cx="24" cy="18" r="8.5" fill="none" stroke="#5F6B85" stroke-width="2"/>' +
        '<path d="M15.5 18h17M24 9.5c3 2.8 3 14.2 0 17M24 9.5c-3 2.8-3 14.2 0 17" fill="none" stroke="#5F6B85" stroke-width="1.5"/>' +
        '</svg>');
    const png = await sharp(svg).resize(48, 36, { fit: 'fill' }).png({ compressionLevel: 9 }).toBuffer();
    fs.writeFileSync(path.join(outDir, 'neutral.png'), png);
}

(async () => {
    const codes = countryCodes();
    if (codes.length < 90) throw new Error(`unexpected country count: ${codes.length}`);
    const outDir = path.join(ROOT, 'desktop', 'src', 'PiaConfig', 'Flags');
    fs.mkdirSync(outDir, { recursive: true });
    for (const code of codes) await renderFlag(code, outDir);
    await renderNeutral(outDir);
    console.log(`wrote ${codes.length} country flags plus neutral.png`);
})().catch(err => {
    console.error(err);
    process.exit(1);
});
