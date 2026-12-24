// School panel for the ACTIVE school: members, invitations, roles and permissions.
// Every action is authorized on the server; hiding controls here is only for convenience.
import { apiRequest } from '../lib/api.js';
import { clearErrors, showFieldErrors, showAlert, showProblem, setBusy, el, wireLogout, formatDate, NETWORK_ERROR, GENERIC_ERROR } from '../lib/ui.js';

const P = {
  viewMembers: 'okul.uyeler.goruntule',
  manageMembers: 'okul.uyeler.yonet',
  manageInvitations: 'okul.davetler.yonet',
  manageRoles: 'okul.roller.yonet',
};
const STATUS = { active: 'Etkin', disabled: 'Askıya alındı', revoked: 'Kaldırıldı', sent: 'Gönderildi', accepted: 'Kabul edildi', expired: 'Süresi doldu', cancelled: 'İptal edildi', declined: 'Reddedildi' };

let school = null;
let roles = [];
let permissions = [];
let editingRoleId = null;
const can = (permission) => school?.isOwner || school?.permissions.includes(permission);

wireLogout();

function pageError(message) {
  const box = document.getElementById('page-alert');
  box.textContent = message;
  box.hidden = false;
}

function sectionError(id, result) {
  const box = document.getElementById(id);
  box.textContent = result ? result.data?.detail || GENERIC_ERROR : NETWORK_ERROR;
  box.hidden = false;
}

async function call(path, options) {
  const result = await apiRequest(path, options);
  if (result.status === 401) window.location.assign('/login?expired=1');
  if (result.status === 403 && result.data?.code === 'no_active_school') window.location.assign('/hesap');
  return result;
}

// ---------------------------------------------------------------- school header

async function loadSchool() {
  const result = await call('/api/schools/current');
  if (!result.ok) {
    pageError(result.data?.detail || GENERIC_ERROR);
    return false;
  }
  school = result.data;
  document.getElementById('school-initials').textContent = school.initials;
  document.getElementById('school-title').textContent = school.name;
  document.getElementById('school-sub').textContent = `${school.level} · ${school.ilce} / ${school.il}`;
  document.getElementById('role-line').textContent = `Bu okuldaki rolünüz: ${school.roles.join(', ')}`;
  document.getElementById('switch-link').hidden = school.schoolCount < 2 && !school.isPlatformAdmin;
  document.getElementById('admin-link').hidden = !school.isPlatformAdmin;
  document.title = `${school.name} — Dersium`;
  return true;
}

// ---------------------------------------------------------------- members

async function loadMembers() {
  const result = await call('/api/school/members');
  if (!result.ok) return sectionError('members-alert', result);
  const manage = can(P.manageMembers);
  document.querySelectorAll('[data-manage-col]').forEach((th) => { th.hidden = !manage; });
  const body = document.getElementById('members-body');
  body.replaceChildren();
  for (const member of result.data) {
    const row = el('tr');
    const roleNames = member.roleIds.map((id) => roles.find((r) => r.id === id)?.name).filter(Boolean);
    row.append(el('td', null, member.displayName + (member.isSelf ? ' (siz)' : '')), el('td', null, member.userName));
    if (manage) row.append(el('td', null, member.email || ''));
    row.append(el('td', null, roleNames.join(', ')), el('td', null, STATUS[member.status] || member.status));
    if (manage) row.append(memberActions(member));
    body.append(row);
  }
}

function memberActions(member) {
  const cell = el('td');
  if (member.isSelf) return cell;
  const details = el('details');
  details.append(el('summary', 'ds-linkbtn', 'Rolleri düzenle'));
  const form = el('form', 'ds-form');
  form.noValidate = true;
  const alert = el('p', 'ds-alert');
  alert.dataset.formAlert = '';
  alert.setAttribute('role', 'alert');
  alert.hidden = true;
  const fieldset = el('fieldset', 'ds-perm-list');
  fieldset.append(el('legend', 'ds-sr-only', `${member.displayName} için roller`));
  for (const role of roles.filter((r) => r.assignable)) {
    const label = el('label', 'ds-check');
    const box = el('input');
    box.type = 'checkbox';
    box.value = role.id;
    box.checked = member.roleIds.includes(role.id);
    label.append(box, el('span', null, role.name));
    fieldset.append(label);
  }
  const save = el('button', 'ds-btn ds-btn--sm ds-btn-primary', 'Kaydet');
  save.type = 'submit';
  form.append(alert, fieldset, save);
  form.addEventListener('submit', async (event) => {
    event.preventDefault();
    clearErrors(form);
    const roleIds = [...fieldset.querySelectorAll('input:checked')].map((b) => b.value);
    if (roleIds.length === 0) return showAlert(form, 'En az bir rol seçin.');
    setBusy(save, true, 'Kaydediliyor…');
    try {
      const result = await call(`/api/school/members/${member.membershipId}/roles`, { method: 'PUT', body: { roleIds } });
      if (result.ok) await refreshAll();
      else showProblem(form, result);
    } catch {
      showAlert(form, NETWORK_ERROR);
    } finally {
      setBusy(save, false);
    }
  });
  details.append(form);

  const toggle = el('button', `ds-btn ds-btn--sm ds-btn-ghost${member.status === 'active' ? ' ds-btn--danger' : ''}`, member.status === 'active' ? 'Askıya al' : 'Yeniden etkinleştir');
  toggle.type = 'button';
  toggle.addEventListener('click', async () => {
    const activate = member.status !== 'active';
    if (!activate && !window.confirm(`${member.displayName} bu okula erişemeyecek. Devam edilsin mi?`)) return;
    setBusy(toggle, true, 'İşleniyor…');
    try {
      const result = await call(`/api/school/members/${member.membershipId}/status`, { method: 'POST', body: { active: activate } });
      if (result.ok) await refreshAll();
      else sectionError('members-alert', result);
    } catch {
      sectionError('members-alert', null);
    } finally {
      setBusy(toggle, false);
    }
  });
  cell.append(details, toggle);
  return cell;
}

// ---------------------------------------------------------------- invitations

function fillInviteRoles() {
  const select = document.getElementById('invite-role');
  select.replaceChildren(new Option('Seçiniz', ''));
  roles.filter((r) => r.assignable).forEach((r) => select.append(new Option(r.name, r.id)));
}

async function loadInvitations() {
  const result = await call('/api/school/invitations');
  const body = document.getElementById('invitations-body');
  body.replaceChildren();
  if (!result.ok) return showAlert(document.getElementById('invite-form'), result.data?.detail || GENERIC_ERROR);
  for (const invitation of result.data) {
    const row = el('tr');
    row.append(el('td', null, invitation.email), el('td', null, invitation.roleName),
      el('td', null, STATUS[invitation.status] || invitation.status), el('td', null, formatDate(invitation.expiresAtUtc)));
    const cell = el('td');
    if (invitation.status === 'sent') {
      const cancel = el('button', 'ds-btn ds-btn--sm ds-btn-ghost ds-btn--danger', 'İptal et');
      cancel.type = 'button';
      cancel.setAttribute('aria-label', `${invitation.email} davetini iptal et`);
      cancel.addEventListener('click', async () => {
        setBusy(cancel, true, 'İptal ediliyor…');
        try {
          const r = await call(`/api/school/invitations/${invitation.id}/cancel`, { method: 'POST' });
          if (r.ok) await loadInvitations();
          else showAlert(document.getElementById('invite-form'), r.data?.detail || GENERIC_ERROR);
        } catch {
          showAlert(document.getElementById('invite-form'), NETWORK_ERROR);
        } finally {
          setBusy(cancel, false);
        }
      });
      cell.append(cancel);
    }
    row.append(cell);
    body.append(row);
  }
}

document.getElementById('invite-form').addEventListener('submit', async (event) => {
  event.preventDefault();
  const form = event.currentTarget;
  const submit = form.querySelector('button[type="submit"]');
  if (submit.disabled) return;
  clearErrors(form);
  const success = document.getElementById('invite-success');
  success.hidden = true;
  const email = document.getElementById('invite-email').value.trim();
  const roleId = document.getElementById('invite-role').value;
  const errors = {};
  if (!email) errors.email = 'E-posta adresini girin.';
  else if (!/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(email)) errors.email = 'Geçerli bir e-posta adresi girin.';
  if (!roleId) errors.roleId = 'Rol seçin.';
  if (showFieldErrors(form, errors)) return;
  setBusy(submit, true, 'Gönderiliyor…');
  try {
    const result = await call('/api/school/invitations', { method: 'POST', body: { email, roleId } });
    if (result.ok) {
      form.reset();
      success.textContent = `${email} adresine davet gönderildi.`;
      success.hidden = false;
      await loadInvitations();
    } else {
      showProblem(form, result);
    }
  } catch {
    showAlert(form, NETWORK_ERROR);
  } finally {
    setBusy(submit, false);
  }
});

// ---------------------------------------------------------------- roles

async function loadRoles() {
  const [r, p] = await Promise.all([call('/api/school/roles'), call('/api/school/permissions')]);
  if (!r.ok || !p.ok) return sectionError('roles-alert', r.ok ? p : r);
  roles = r.data;
  permissions = p.data;
  const manage = can(P.manageRoles);
  document.querySelector('[data-roles-manage]').hidden = !manage;
  document.getElementById('role-form').hidden = !manage;
  const body = document.getElementById('roles-body');
  body.replaceChildren();
  for (const role of roles) {
    const row = el('tr');
    const names = role.isOwnerRole ? 'Tüm yetkiler' : role.permissions.map((k) => permissions.find((x) => x.key === k)?.name || k).join(', ') || 'Yetki yok';
    row.append(el('td', null, role.name), el('td', null, names), el('td', null, String(role.memberCount)));
    if (manage) {
      const cell = el('td');
      if (role.editable) {
        const edit = el('button', 'ds-btn ds-btn--sm ds-btn-ghost', 'Düzenle');
        edit.type = 'button';
        edit.setAttribute('aria-label', `${role.name} rolünü düzenle`);
        edit.addEventListener('click', () => startEdit(role));
        const remove = el('button', 'ds-btn ds-btn--sm ds-btn-ghost ds-btn--danger', 'Sil');
        remove.type = 'button';
        remove.setAttribute('aria-label', `${role.name} rolünü sil`);
        remove.addEventListener('click', () => deleteRole(role, remove));
        cell.append(edit, ' ', remove);
      }
      row.append(cell);
    }
    body.append(row);
  }
  renderPermissionChoices([]);
}

function renderPermissionChoices(selected) {
  const box = document.getElementById('role-permissions');
  box.replaceChildren();
  for (const permission of permissions) {
    const label = el('label', 'ds-check');
    const input = el('input');
    input.type = 'checkbox';
    input.value = permission.key;
    input.checked = selected.includes(permission.key);
    // Policy: a user cannot grant a permission they do not hold.
    input.disabled = !can(permission.key);
    const text = el('span');
    text.append(el('strong', null, permission.name), ` — ${permission.description}`);
    label.append(input, text);
    box.append(label);
  }
}

function startEdit(role) {
  editingRoleId = role.id;
  document.getElementById('role-form-title').textContent = `“${role.name}” rolünü düzenle`;
  document.getElementById('role-name').value = role.name;
  document.getElementById('role-cancel').hidden = false;
  renderPermissionChoices(role.permissions);
  document.getElementById('role-name').focus();
}

function resetRoleForm() {
  editingRoleId = null;
  const form = document.getElementById('role-form');
  form.reset();
  clearErrors(form);
  document.getElementById('role-form-title').textContent = 'Yeni rol';
  document.getElementById('role-cancel').hidden = true;
  renderPermissionChoices([]);
}

document.getElementById('role-cancel').addEventListener('click', resetRoleForm);

async function deleteRole(role, button) {
  if (!window.confirm(`“${role.name}” rolü silinsin mi?`)) return;
  setBusy(button, true, 'Siliniyor…');
  try {
    const result = await call(`/api/school/roles/${role.id}`, { method: 'DELETE' });
    if (result.ok) await refreshAll();
    else sectionError('roles-alert', result);
  } catch {
    sectionError('roles-alert', null);
  } finally {
    setBusy(button, false);
  }
}

document.getElementById('role-form').addEventListener('submit', async (event) => {
  event.preventDefault();
  const form = event.currentTarget;
  const submit = document.getElementById('role-submit');
  if (submit.disabled) return;
  clearErrors(form);
  const name = document.getElementById('role-name').value.trim();
  if (!name) return showFieldErrors(form, { name: 'Rol adını girin.' });
  const selected = [...document.querySelectorAll('#role-permissions input:checked')].map((i) => i.value);
  setBusy(submit, true, 'Kaydediliyor…');
  try {
    const result = editingRoleId
      ? await call(`/api/school/roles/${editingRoleId}`, { method: 'PUT', body: { name, permissions: selected } })
      : await call('/api/school/roles', { method: 'POST', body: { name, permissions: selected } });
    if (result.ok) {
      resetRoleForm();
      await refreshAll();
    } else {
      showProblem(form, result);
    }
  } catch {
    showAlert(form, NETWORK_ERROR);
  } finally {
    setBusy(submit, false);
  }
});

// ---------------------------------------------------------------- init

async function refreshAll() {
  if (!(await loadSchool())) return;
  const viewMembers = can(P.viewMembers);
  document.getElementById('roles-section').hidden = !viewMembers;
  document.getElementById('members-section').hidden = !viewMembers;
  document.getElementById('invitations-section').hidden = !can(P.manageInvitations);
  if (viewMembers || can(P.manageInvitations)) await loadRoles();
  if (viewMembers) await loadMembers();
  if (can(P.manageInvitations)) {
    fillInviteRoles();
    await loadInvitations();
  }
}

try {
  await refreshAll();
} catch {
  pageError(NETWORK_ERROR);
}
