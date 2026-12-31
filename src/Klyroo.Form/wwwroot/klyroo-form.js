// Optional helpers of Klyroo.Form. Every call is best effort: the components work without them, they only move focus and add keys to the tabs.
const FOCUSABLE = 'input:not([type="hidden"]):not([disabled]), select:not([disabled]), textarea:not([disabled]), button:not([disabled]), [tabindex]:not([tabindex="-1"])';

// Focuses the element with this id, or its first focusable descendant (a radio group or a rating keeps its id on the wrapper).
export function focusById(id) {
  const root = document.getElementById(id);
  if (!root) return false;
  // A field inside a closed <details> (a collapsible group) cannot take focus: open the groups around it first.
  for (let el = root.parentElement; el; el = el.parentElement) {
    if (el instanceof HTMLDetailsElement && !el.open) el.open = true;
  }
  const direct = root.matches(FOCUSABLE) || root.getAttribute('tabindex') === '-1';
  const target = direct ? root : (root.querySelector(FOCUSABLE) ?? root);
  target.focus({ preventScroll: false });
  target.scrollIntoView?.({ block: 'center', behavior: 'instant' });
  return document.activeElement === target;
}

let tabKeys = false;

// The keys of the WAI-ARIA tabs pattern, for every tabbed container of the page. One listener is enough, whatever the number of forms.
// True tells the component that the arrows work, so it can leave a single tab in the Tab order.
export function enableTabKeys() {
  if (!tabKeys) document.addEventListener('keydown', onTabKey);
  tabKeys = true;
  return true;
}

function onTabKey(event) {
  if (event.defaultPrevented || event.altKey || event.ctrlKey || event.metaKey || event.shiftKey) return;
  // A tab without a tabindex posts the form (static server rendering) or belongs to a form whose script is not ready: an arrow must not press it.
  const tab = event.target.closest?.('[data-slot="form-tab-trigger"][tabindex]');
  const list = tab?.closest('[role="tablist"]');
  if (!list) return;
  const tabs = [...list.querySelectorAll('[role="tab"]:not(:disabled)')];
  const next = getComputedStyle(list).direction === 'rtl' ? 'ArrowLeft' : 'ArrowRight';
  const previous = next === 'ArrowLeft' ? 'ArrowRight' : 'ArrowLeft';
  const index = tabs.indexOf(tab);
  const target = {
    [next]: tabs[(index + 1) % tabs.length],
    [previous]: tabs[(index - 1 + tabs.length) % tabs.length],
    Home: tabs[0],
    End: tabs[tabs.length - 1],
  }[event.key];
  if (!target) return;
  event.preventDefault();
  if (target === tab) return;
  target.focus();
  target.click();
}
