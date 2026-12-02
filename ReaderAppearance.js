(appearance => {
    if (location.origin !== 'https://weread.qq.com' ||
        !location.pathname.startsWith('/web/reader/') || !document.head || !document.body) return;

    const root = document.documentElement;
    const layoutChanged = root.hasAttribute('data-readingdesk-reading-only') !== appearance.readingOnly;
    root.toggleAttribute('data-readingdesk-translucent', appearance.translucent);
    root.toggleAttribute('data-readingdesk-ink', appearance.ink !== null);
    root.toggleAttribute('data-readingdesk-reading-only', appearance.readingOnly);

    const styleId = 'readingdesk-appearance';
    if (!document.getElementById(styleId)) {
        const style = document.createElement('style');
        style.id = styleId;
        style.textContent = `
            html[data-readingdesk-reading-only] body.wr_page_reader
                :is(.readerTopBar, .readerControls, .renderTarget_pager, .renderTargetPageInfo_header) {
                display: none !important;
            }
            html[data-readingdesk-reading-only],
            html[data-readingdesk-reading-only] body.wr_page_reader,
            html[data-readingdesk-reading-only] .readerChapterContent_container {
                scrollbar-width: none;
            }
            html[data-readingdesk-reading-only] {
                /* The page keeps its canvas padding for pagination. Move that padding outside the visible area. */
                --readingdesk-side-space: clamp(0px, calc(var(--wr-reader-render-canvasXAround, 70px) - 12px), 90px);
                --readingdesk-top-space: clamp(0px, calc(var(--wr-reader-render-canvasTop, 84px) - 12px), 110px);
                --readingdesk-bottom-space: clamp(0px, calc(var(--wr-reader-render-canvasBottom, 70px) - 10px), 110px);
            }
            html[data-readingdesk-reading-only]:has(body.wr_page_reader .wr_horizontalReader),
            html[data-readingdesk-reading-only] body.wr_page_reader:has(.wr_horizontalReader) {
                overflow: clip !important;
            }
            html[data-readingdesk-reading-only] body.wr_page_reader .readerChapterContent_container {
                padding: 0 !important;
            }
            html[data-readingdesk-reading-only] body.wr_page_reader .readerChapterContent {
                box-sizing: border-box !important;
                width: 100% !important;
                max-width: none !important;
                margin: 0 !important;
                padding: 0 !important;
                border: 0 !important;
                border-radius: 0 !important;
            }
            html[data-readingdesk-reading-only] body.wr_page_reader :is(.app_content_in_reader, .readerContent .app_content) {
                box-sizing: border-box !important;
                width: 100% !important;
                max-width: none !important;
                margin: 0 !important;
                padding: 12px !important;
            }
            html[data-readingdesk-reading-only] body.wr_page_reader .wr_horizontalReader .readerChapterContent {
                flex: none !important;
                width: calc(100% + var(--readingdesk-side-space) + var(--readingdesk-side-space)) !important;
                height: calc(100dvh + var(--readingdesk-top-space) + var(--readingdesk-bottom-space)) !important;
                max-height: none !important;
                margin-block: calc(0px - var(--readingdesk-top-space)) calc(0px - var(--readingdesk-bottom-space)) !important;
                margin-inline: calc(0px - var(--readingdesk-side-space)) !important;
            }
            body.wr_page_reader {
                --readingdesk-chrome: #26332b;
                --readingdesk-border: rgb(178 208 186 / 24%);
                --readingdesk-chrome-text: #e1e8dc;
            }
            body.wr_page_reader.wr_whiteTheme, .wr_whiteTheme body.wr_page_reader {
                --readingdesk-chrome: #f7f2e7;
                --readingdesk-border: rgb(47 83 65 / 24%);
                --readingdesk-chrome-text: #315440;
            }
            body.wr_page_reader :is(.readerTopBar, .readerControls_item) {
                background-color: var(--readingdesk-chrome) !important;
                box-shadow: inset 0 0 0 1px var(--readingdesk-border) !important;
            }
            body.wr_page_reader .readerTopBar {
                border-radius: 8px;
            }
            body.wr_page_reader .readerTopBar :is(.readerTopBar_title, .readerTopBar_title_link, .readerTopBar_link) {
                color: var(--readingdesk-chrome-text);
            }
            body.wr_page_reader .readerControls_item:focus-visible {
                outline: 2px solid var(--readingdesk-chrome-text);
                outline-offset: 2px;
            }
            html[data-readingdesk-translucent]:has(> body.wr_page_reader),
            html[data-readingdesk-translucent] body.wr_page_reader,
            html[data-readingdesk-translucent] body.wr_page_reader :is(.app, .routerView, .readerContent,
                .app_content, .wr_horizontalReader, .wr_horizontalReader_app_content,
                .readerChapterContent_container, .readerChapterContent, .renderTargetContainer, .renderTargetContent) {
                background: transparent !important;
            }
            html[data-readingdesk-translucent] body.wr_page_reader
                :is(.readerChapterContent, .renderTargetContainer, .readerTopBar)::before,
            html[data-readingdesk-translucent] body.wr_page_reader
                :is(.readerChapterContent, .renderTargetContainer, .readerTopBar)::after {
                background: transparent !important;
            }
            html[data-readingdesk-translucent] body.wr_page_reader :is(.readerTopBar, .readerControls_item) {
                background: transparent !important;
                box-shadow: inset 0 0 0 1px rgb(45 76 59 / 45%) !important;
                color: #294634 !important;
                text-shadow: 0 0 2px #fff;
            }
            html[data-readingdesk-translucent] body.wr_page_reader .readerTopBar {
                border-radius: 8px;
            }
            html[data-readingdesk-translucent] body.wr_page_reader .readerTopBar_inner {
                background: transparent !important;
            }
            html[data-readingdesk-translucent] body.wr_page_reader .readerTopBar
                :is(.readerTopBar_title, .readerTopBar_title_link, .readerTopBar_link, .readerTopBar_addToShelf) {
                color: #294634 !important;
                text-shadow: 0 0 2px #fff;
            }
            html[data-readingdesk-translucent] body.wr_page_reader .readerControls_item:is(:hover, :focus-visible) {
                box-shadow: inset 0 0 0 2px rgb(45 76 59 / 75%) !important;
            }
            html[data-readingdesk-ink] body.wr_page_reader .readerChapterContent .wr_canvasContainer canvas {
                filter: url(#readingdesk-ink-filter) drop-shadow(0 0 1px var(--readingdesk-ink-shadow)) !important;
            }
            html[data-readingdesk-ink] body.wr_page_reader :is(.renderTargetContent, .reader_flyleaf_container)
                :is(.wr_absolute:not(img):not(hr), h1, h2, h3, p, a),
            html[data-readingdesk-ink] body.wr_page_reader .reader_flyleaf_container
                :is(.wr_flyleaf_page_bookInfo_header_title, .wr_flyleaf_page_bookInfo_header_author) {
                color: var(--readingdesk-ink) !important;
                text-shadow: 0 0 1px var(--readingdesk-ink-shadow) !important;
            }
        `;
        document.head.append(style);
        document.addEventListener('keydown', event => {
            if (!root.hasAttribute('data-readingdesk-reading-only') || !document.body.matches('.wr_page_reader') ||
                event.ctrlKey || event.altKey || event.metaKey || event.shiftKey ||
                (event.target instanceof Element && event.target.closest('input, textarea, select, [contenteditable=true]'))) return;
            const next = event.key === 'ArrowRight' || event.key === 'PageDown';
            const previous = event.key === 'ArrowLeft' || event.key === 'PageUp';
            if ((!next && !previous) || !document.querySelector('.wr_horizontalReader')) return;
            const pager = document.querySelector(next ? '.renderTarget_pager_button_right' :
                '.renderTarget_pager_button_left, .renderTarget_pager_button:not(.renderTarget_pager_button_right)');
            if (!pager) return;
            event.preventDefault();
            event.stopImmediatePropagation();
            pager.click();
        }, true);
    }

    if (layoutChanged)
        requestAnimationFrame(() => window.dispatchEvent(new Event('resize')));

    if (appearance.ink === null) return;
    root.style.setProperty('--readingdesk-ink', appearance.ink);
    root.style.setProperty('--readingdesk-ink-shadow', appearance.shadow);

    let matrix = document.getElementById('readingdesk-ink-matrix');
    if (!matrix) {
        const svgNamespace = 'http://www.w3.org/2000/svg';
        const svg = document.createElementNS(svgNamespace, 'svg');
        svg.setAttribute('aria-hidden', 'true');
        svg.style.cssText = 'position:absolute;width:0;height:0;pointer-events:none';
        const filter = document.createElementNS(svgNamespace, 'filter');
        filter.id = 'readingdesk-ink-filter';
        filter.setAttribute('color-interpolation-filters', 'sRGB');
        matrix = document.createElementNS(svgNamespace, 'feColorMatrix');
        matrix.id = 'readingdesk-ink-matrix';
        matrix.setAttribute('type', 'matrix');
        filter.append(matrix);
        svg.append(filter);
        document.body.append(svg);
    }
    const [red, green, blue] = appearance.rgb;
    matrix.setAttribute('values', `0 0 0 0 ${red}  0 0 0 0 ${green}  0 0 0 0 ${blue}  0 0 0 1 0`);
})(READINGDESK_SETTINGS);
