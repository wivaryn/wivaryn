#pragma once

inline constexpr char selection_script[] = R"JS(
(() => {
  const elementOf = node => node?.nodeType === Node.ELEMENT_NODE ? node : node?.parentElement;
  const isEditable = node => {
    const element = elementOf(node);
    return element instanceof HTMLInputElement || element instanceof HTMLTextAreaElement ||
      !!element?.isContentEditable;
  };
  const eventTarget = event => event.composedPath().find(node => node instanceof Element);
  document.addEventListener('selectstart', event => {
    const target = eventTarget(event);
    if (!isEditable(target) && (!target || target === document.body ||
        target === document.documentElement ||
        target.closest('button,nav,[data-wd-no-select]')))
      event.preventDefault();
  }, true);
  document.addEventListener('keydown', event => {
    if ((event.ctrlKey || event.metaKey) && !event.altKey &&
        event.key.toLowerCase() === 'a' && !isEditable(eventTarget(event)))
      event.preventDefault();
  }, true);
})();
)JS";
