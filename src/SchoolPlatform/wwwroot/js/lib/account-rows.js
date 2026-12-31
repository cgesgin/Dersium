// List rows shared by the account portal pages.
import { el, formatDay, statusLabel } from './ui.js';

export function row(initials, title, sub, actions) {
  const item = el('li', 'ds-row ds-row--wrap');
  const box = el('span', 'ds-initials', initials);
  box.setAttribute('aria-hidden', 'true');
  const main = el('span', 'ds-row-main');
  main.append(el('span', 'ds-row-title', title), el('span', 'ds-row-sub', sub));
  const buttons = el('span', 'ds-row-actions');
  buttons.append(...actions);
  item.append(box, main, buttons);
  return item;
}

const STATUS = { received: 'Alındı', under_review: 'İnceleniyor', approved: 'Onaylandı', rejected: 'Reddedildi', active: 'Okul açıldı' };
const TONE = { received: 'wait', under_review: 'wait', approved: 'wait', rejected: 'off', active: 'ok' };

/** Unfinished applications: the step they are at (1-4), whether it is still running, and what it means. */
const STAGES = {
  received: { step: 1, running: false, text: 'Başvurunuz alındı, inceleme sırasını bekliyor.' },
  under_review: { step: 2, running: true, text: 'Ekibimiz başvurunuzu inceliyor.' },
  approved: { step: 3, running: true, text: 'Başvurunuz onaylandı, okulunuz açılıyor.' },
};

export const isOngoing = (application) => application.status in STAGES;

export const stageOf = (application) => STAGES[application.status];

/** State of one of the four steps: done, current or pending. */
export function stepState(stage, step) {
  if (step < stage.step || (step === stage.step && !stage.running)) return 'done';
  return step === stage.step ? 'current' : 'pending';
}

export function applicationRow(application) {
  const sub = [application.number, formatDay(application.submittedAtUtc), application.note].filter(Boolean).join(' · ');
  return row(application.schoolInitials, application.schoolName, sub, [statusLabel(STATUS[application.status] || application.status, TONE[application.status])]);
}
