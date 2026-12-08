/// <reference types="node" />
import { readFile } from 'node:fs/promises';
import { compile } from 'tailwindcss';
import { expect, it } from 'vitest';

it('applies the dark palette in explicit dark mode or system dark mode only', async () => {
    const source = await readFile('src/index.css', 'utf8');
    const compiler = await compile(source.replace('@import "tailwindcss";', ''));
    const style = document.createElement('style');
    style.textContent = compiler.build([]);
    const app = document.createElement('div');
    app.id = 'root';
    const shell = app.appendChild(document.createElement('main'));
    shell.className = 'bg-slate-50';
    document.head.append(style);
    document.body.append(app);

    try {
        const matchesDarkBackground = (rules: CSSRuleList) => Array.from(rules).some(rule =>
            rule.type === CSSRule.STYLE_RULE &&
            (rule as CSSStyleRule).style.getPropertyValue('background-color') === 'var(--color-slate-950)' &&
            shell.matches((rule as CSSStyleRule).selectorText),
        );
        const rules = style.sheet!.cssRules;
        const system = Array.from(rules).find(
            (rule): rule is CSSMediaRule => rule.type === CSSRule.MEDIA_RULE &&
                (rule as CSSMediaRule).conditionText === '(prefers-color-scheme: dark)',
        )!;

        document.documentElement.dataset.theme = 'dark';
        expect(matchesDarkBackground(rules)).toBe(true);
        expect(matchesDarkBackground(system.cssRules)).toBe(false);
        document.documentElement.dataset.theme = 'light';
        expect(matchesDarkBackground(rules)).toBe(false);
        expect(matchesDarkBackground(system.cssRules)).toBe(false);
        delete document.documentElement.dataset.theme;
        expect(matchesDarkBackground(rules)).toBe(false);
        expect(matchesDarkBackground(system.cssRules)).toBe(true);
    } finally {
        delete document.documentElement.dataset.theme;
        app.remove();
        style.remove();
    }
});
