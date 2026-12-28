'use strict';

// Lower-bound observations, not an inventory snapshot or confirmed acquisition history.
const validId = x => typeof x === 'string' && /^[A-Za-z0-9_.-]{1,100}$/.test(x);
const time = x => typeof x === 'number' && Number.isFinite(x) && x >= 0 ? x : null;
const amount = x => Number.isSafeInteger(x) ? x : null;
function summarize(economy, metadata = {}) {
  if (!economy || typeof economy !== 'object' || Array.isArray(economy)) throw Error('Invalid growth-economy input');
  const observations = Array.isArray(economy.observedContent) ? economy.observedContent : null;
  const debits = Array.isArray(economy.observedPurchases) ? economy.observedPurchases : null;
  const seen = new Map();
  let ignoredObservations = 0;
  for (const row of observations || []) {
    if (!validId(row?.targetId)) { ignoredObservations++; continue; }
    const owned = time(row.firstObservedOwnedStageSeconds), equipped = time(row.firstObservedEquippedStageSeconds);
    if (owned === null && equipped === null) { ignoredObservations++; continue; }
    const old = seen.get(row.targetId) || { targetId: row.targetId, firstObservedOwnedStageSeconds: null, firstObservedEquippedStageSeconds: null };
    if (owned !== null && (old.firstObservedOwnedStageSeconds === null || owned < old.firstObservedOwnedStageSeconds)) old.firstObservedOwnedStageSeconds = owned;
    if (equipped !== null && (old.firstObservedEquippedStageSeconds === null || equipped < old.firstObservedEquippedStageSeconds)) old.firstObservedEquippedStageSeconds = equipped;
    seen.set(row.targetId, old);
  }
  const referenceNames = metadata.currentQaNames && typeof metadata.currentQaNames === 'object' ? metadata.currentQaNames : {};
  const nameFor = id => typeof referenceNames[id] === 'string' && referenceNames[id].length <= 120 ? referenceNames[id] : null;
  const entries = [...seen.values()].sort((a,b) => a.targetId.localeCompare(b.targetId)).map(x => ({ ...x, currentQaReferenceName: nameFor(x.targetId), runRecordedName:nameFor(x.targetId) }));
  const purchases = (debits || []).map(row => ({ targetId: validId(row?.targetId) ? row.targetId : null,
    currentQaReferenceName: validId(row?.targetId) ? nameFor(row.targetId) : null, runRecordedName:validId(row?.targetId)?nameFor(row.targetId):null,
    ledgerWallSeconds: time(row?.ledgerWallSeconds), goldDelta: amount(row?.observed) }));
  return { schemaVersion: 1, tool: 'qa-collection-observation-v1',
    runId: validId(metadata.runId) ? metadata.runId : null,
    gameBuildHash: typeof metadata.gameBuildHash === 'string' && /^[a-f0-9]{64}$/i.test(metadata.gameBuildHash) ? metadata.gameBuildHash : null,
    sourceVerdict: typeof metadata.sourceVerdict === 'string' ? metadata.sourceVerdict : null,
    observed: { available: observations !== null, items: observations === null ? null : entries,
      distinctOwnedAtObservation: observations === null ? null : entries.filter(x => x.firstObservedOwnedStageSeconds !== null).length,
      distinctEquippedAtObservation: observations === null ? null : entries.filter(x => x.firstObservedEquippedStageSeconds !== null).length,
      ignoredRows: observations === null ? null : ignoredObservations,
      scope: '샘플에서 확인한 서로 다른 대상의 수입니다. 실행 종료 시 보유 수량이나 전체 수집 내역이 아닙니다.' },
    purchases: { available: debits !== null, rows: debits === null ? null : purchases,
      scope: '구매 차감 관찰이며 획득 완료 또는 중복 획득을 뜻하지 않습니다.' },
    collectionRate: null, themeProgress: null, employeeCollection: null, recipeCollection: null, duplicateAcquisitions: null,
    limitations: ['전체 목록과 현재 전체 보유 자료가 없어 수집률·테마 달성률은 미확인입니다.',
      '보유·배치 관측은 Stage 기준이며 구매 차감 시간은 원장 기준입니다. 두 시각을 직접 빼지 않습니다.',
      '직원·레시피 수집과 중복 획득은 이 입력으로 확인할 수 없습니다.',
      '표시한 이름은 이 실행에 보존한 입력만 사용합니다. 과거 이름을 수집하지 않은 경우 미확인으로 남깁니다. currentQaReferenceName은 구형 파일 호환 필드명입니다.'] };
}
const esc = x => String(x ?? '미수집').replace(/[&<>"']/g, c => ({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]));
const seconds = n => n === null ? '미수집' : `${n.toFixed(1)}초`;
function html(result) {
  const entries = result.observed.items;
  const label = x => `${esc(x.currentQaReferenceName)} (${esc(x.targetId)})`;
  const rows = entries?.map(x => `<tr><td>${label(x)}</td><td>${esc(seconds(x.firstObservedOwnedStageSeconds))}</td><td>${esc(seconds(x.firstObservedEquippedStageSeconds))}</td></tr>`).join('') || '<tr><td colspan="3">관측 기록 없음 또는 미수집</td></tr>';
  const purchases = result.purchases.rows?.map(x=>`<tr><td>${label(x)}</td><td>${esc(seconds(x.ledgerWallSeconds))}</td><td>${esc(x.goldDelta)}</td></tr>`).join('') || '<tr><td colspan="3">구매 차감 기록 없음 또는 미수집</td></tr>';
  return `<!doctype html><html lang="ko"><meta charset="utf-8"><title>수집 관찰</title><style>body{font:16px/1.6 system-ui,sans-serif;max-width:1000px;margin:40px auto;padding:0 24px;color:#17304b}table{border-collapse:collapse;width:100%;margin:18px 0}th,td{padding:12px;text-align:left;border-bottom:1px solid #ccd6df}.note{padding:16px;background:#fff6df}</style><h1>수집 관찰</h1><p>실행 ${esc(result.runId)} · 원본 판정 ${esc(result.sourceVerdict)}</p><p class="note">${esc(result.observed.scope)} ${esc(result.purchases.scope)} 수집률과 획득 성공은 이 자료만으로 판단할 수 없습니다.</p><h2>보유·배치가 관찰된 대상</h2><p>보유 관찰 ${esc(result.observed.distinctOwnedAtObservation)}종 · 배치 관찰 ${esc(result.observed.distinctEquippedAtObservation)}종</p><table><tr><th>게임 데이터 ID</th><th>최초 보유 관찰: Stage 기준</th><th>최초 배치 관찰: Stage 기준</th></tr>${rows}</table><h2>구매 차감 기록</h2><table><tr><th>게임 데이터 ID</th><th>원장 기준 시각</th><th>Gold 변동</th></tr>${purchases}</table><ul>${result.limitations.map(x=>`<li>${esc(x)}</li>`).join('')}</ul></html>`;
}
module.exports = { summarize, html };
