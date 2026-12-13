// Run from the checkout root with the sibling BlazorPublisher repository available.
// This small static renderer accepts only the two reviewed, version-pinned fixtures.
import { readFileSync, writeFileSync, mkdirSync } from 'node:fs';
import { createHash } from 'node:crypto';
import assert from 'node:assert/strict';

const templates = 'src/PublisherStudio.Web/Configuration/Templates/Publisher';
const target = 'src/LocalGPT.Public/wwwroot/examples';
const revision = '2a433a906028f08dc7ad623845fe9c43d676e626';
const source = 'https://github.com/Michi0403/BlazorPublisher/blob/' + revision + '/';
mkdirSync(target, {recursive:true});

function block(element) {
    const {x,y,width,height,fill,shape,cornerRadiusMm,previewHtml,dataUrl,name} = element;
    const rect = 'left:' + x/2.97 + '%;top:' + y/1.67 + '%;width:' + width/2.97 + '%;height:' + height/1.67 + '%';
    switch (element.$type) {
        case 'shape':
            return '<div style="' + rect + ';background:' + fill + ';border-radius:' +
                (shape === 'Ellipse' ? '50%' : (cornerRadiusMm || 0)/2.97 + 'cqw') + '"></div>';
        case 'image':
            assert.match(dataUrl, /^data:image\/svg\+xml;base64,[a-zA-Z0-9+/=]+$/);
            return '<img alt="' + name + '" style="' + rect + '" src="' + dataUrl + '">';
        case 'text': {
            const content = previewHtml.replace(/([0-9.]+)pt(\/[0-9.]+)? Segoe UI/g, (_, pt, lineHeight = '') =>
                (Number(pt)*25.4/72/2.97).toFixed(3) + 'cqw' + lineHeight + ' system-ui,sans-serif')
                .replace(/(\d+)px/g, (_, px) => (Number(px)/11.22).toFixed(3) + 'cqw');
            assert.doesNotMatch(content, /[0-9]pt|<(?!\/?(?:h[123]|p|br|strong)\b)|\bon\w+\s*=|url\(/i);
            return '<div style="' + rect + '">' + content + '</div>';
        }
        default: throw Error('Unsupported template object');
    }
}

for (const [file, hash] of [
    ['photo-blog','e63056ee73229c17a049ae3220b6421c51187ff8c024434625f7ebda071626e4'],
    ['business-presentation','fe24b75879ee4d44406758000fdee0e32ce5ac2951e8b320b1f89fa99a719e6f']
]) {
    const path = templates + '/' + file + '.pubstudio.json';
    const bytes = readFileSync('../BlazorPublisher/' + path);
    assert.equal(createHash('sha256').update(bytes).digest('hex'),hash,'Review the changed template before publishing it');
    const {name,pages} = JSON.parse(bytes);
    const links = pages.map((page,i) => '<a href="#page' + i + '">' + page.name + '</a>');
    const sections = pages.map(({name,background,widthMm,heightMm,elements},i) => {
        assert.equal(widthMm,297);
        assert.equal(heightMm,167);
        return '<section id="page' + i + '" aria-label="' + name + '" style="background:' + background + '">' +
            elements.sort((a,b) => a.zIndex - b.zIndex).map(block).join('\n') + '</section>';
    });
    writeFileSync(target + '/' + file + '.html',[
        '<!doctype html><html lang="en"><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">',
        '<meta http-equiv="Content-Security-Policy" content="default-src \'none\'; img-src data:; style-src \'unsafe-inline\'">',
        '<title>' + name + ' · PublisherStudio sample</title>',
        '<style>body{background:#121127;color:#faf8ff;margin:0 auto;width:min(96%,84rem);font:1rem/1.4 system-ui}a{color:#b4eddf}nav,footer{display:flex;align-items:center;gap:1em;flex-wrap:wrap;margin:1em 0}section{position:relative;container-type:inline-size;aspect-ratio:297/167;overflow:hidden;margin-bottom:1em;scroll-margin:.5rem}section>*{position:absolute}img{object-fit:cover;object-position:left}section:target{outline:2px solid #b4eddf}footer{font-size:.875rem}</style>',
        '<nav><a href="/publisherstudio/features">← Gallery</a><strong>' + name + '</strong>' + links.join(' ') + '</nav>',
        '<main>' + sections.join('\n') + '</main>',
        '<footer>Static adaptation of the PublisherStudio template · © 2026 Michael Fleischer',
        '<a href="' + source + path + '">Original project</a><a href="' + source + 'LICENSE">Apache 2.0</a></footer></html>',''
    ].join('\n'));
}
