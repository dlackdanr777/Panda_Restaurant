'use strict';

// Display-only projection of records already bound by qa-analyze. This module
// never treats an accepted action, a catalog definition or a wallet debit as
// proof of a complete account inventory or successful purchase.
const object=x=>x&&typeof x==='object'&&!Array.isArray(x)?x:null;
const text=x=>typeof x==='string'&&x.length<=300?x:null;
const integer=x=>typeof x==='number'&&Number.isSafeInteger(x)?x:null;
const nonnegative=x=>integer(x)!==null&&x>=0?x:null;
const eventInteger=x=>nonnegative(x)??(typeof x==='string'&&/^(0|[1-9][0-9]*)$/.test(x)&&Number.isSafeInteger(Number(x))?Number(x):null);
const sum=values=>{let total=0n;for(const value of values){if(integer(value)===null)return null;total+=BigInt(value);}return total<=BigInt(Number.MAX_SAFE_INTEGER)&&total>=BigInt(Number.MIN_SAFE_INTEGER)?Number(total):null;};
const label=(names,id)=>text(object(names)?.[id]);
const named=(names,id)=>({id:text(id),name:label(names,id)});
const transactionId=x=>text(x?.transactionId)??text(x?.id);

function recordsForA7(view,names,context={}){
  const report=object(context.report),stream=object(context.stream);
  const sameRun=!!report&&text(view?.runId)!==null&&report.runId===view.runId;
  const rawPayment=object(view?.testPurchase);
  const payment=rawPayment&&rawPayment.kind==='QA_LOCAL_TEST_ONLY'&&rawPayment.runId===view?.runId&&rawPayment.available!==false&&Array.isArray(rawPayment.entries)?rawPayment:null;
  const entries=payment?payment.entries:[];
  const first=sameRun&&Array.isArray(report.events)?report.events.find(e=>e?.kind==='시작 상태'):null;
  const growthDiamonds=first&&first.playSeconds===0?eventInteger(first.diamonds):null;
  const growthGold=first&&first.playSeconds===0?eventInteger(first.gold):null;

  const transactions=stream?.available===true&&Array.isArray(stream.transactionObservations)?stream.transactionObservations:null;
  const items=[],unconfirmedItems=[],seen=new Set();
  for(const row of transactions||[]){
    if(row?.kind!=='BALANCE_MUTATION'||!['FURNITURE_PURCHASE','RECIPE_PURCHASE'].includes(row.source))continue;
    const id=text(row.reference),tid=transactionId(row),key=JSON.stringify([tid,id]);
    if(!id||!tid||seen.has(key))continue;
    seen.add(key);
    const kind=row.source==='FURNITURE_PURCHASE'?'furniture':'recipe';
    const ownedSource=kind==='furniture'?'FURNITURE_OWNERSHIP':'RECIPE_OWNERSHIP';
    const amount=integer(row.amount),before=nonnegative(row.before),after=nonnegative(row.after);
    const confirmation=transactions.find(x=>x?.kind==='GAME_CONFIRMATION'&&x.source===ownedSource&&x.id===tid&&x.reference===id&&x.condition===true&&x.afterStop===false);
    const balanceValid=amount!==null&&amount<=0&&before!==null&&after!==null&&BigInt(after)-BigInt(before)===BigInt(amount);
    const confirmed=row.condition===true&&row.afterStop===false&&balanceValid&&confirmation&&integer(confirmation.amount)===-amount;
    const item={...named(names,id),kind,quantity:null,currency:'Gold',cost:amount!==null&&amount<=0?-amount:null,transactionId:tid,
      evidence:{type:'BALANCE_AND_OWNERSHIP_SAME_TRANSACTION',balanceSequence:integer(row.sequence),confirmationSequence:integer(confirmation?.sequence),ownershipConfirmed:!!confirmed,quantityRecorded:false}};
    if(confirmed)items.push(item);
    else unconfirmedItems.push({...item,status:'UNCONFIRMED',reason:'차감과 같은 거래의 보유 확인이 모두 확인되지 않았습니다.'});
  }
  // Older records may have a debit ledger without transaction confirmations.
  // Preserve the debit as unconfirmed rather than silently promoting it.
  if(!transactions&&Array.isArray(context.growthEconomy?.timeline)){
    for(const row of context.growthEconomy.timeline){
      if(!['furnitureSpend','recipeSpend'].includes(row?.kind))continue;
      unconfirmedItems.push({...named(names,row.targetId),kind:row.kind==='furnitureSpend'?'furniture':'recipe',quantity:null,currency:'Gold',cost:integer(row.observed)!==null&&row.observed<=0?-row.observed:null,transactionId:null,status:'DEBIT_ONLY',reason:'구매 차감 관측만 기록됐으며 보유 확인 거래는 미기록입니다.',evidence:{type:'LEDGER_DEBIT_ONLY',ledgerSequence:integer(row.sequence),quantityRecorded:false}});
    }
  }
  for(const row of entries){
    if(row?.kind!=='VIP_FURNITURE_PURCHASE')continue;
    const id=text(row.productId),tid=transactionId(row),price=nonnegative(row.result?.price),delta=integer(row.diamondDelta);
    const confirmed=row.status==='COMPLETED'&&row.result?.owned===true&&row.result?.currency==='Dia'&&price!==null&&delta!==null&&delta===-price;
    const item={...named(names,id),kind:'furniture',quantity:null,currency:'Dia',cost:price,transactionId:tid,
      evidence:{type:'LOCAL_COMMERCE_PURCHASE',status:text(row.status),ownershipConfirmed:row.result?.owned===true,floor:text(row.result?.floor),quantityRecorded:false}};
    if(confirmed&&id&&tid)items.push(item);
    else unconfirmedItems.push({...item,status:text(row.status)??'NOT_RECORDED',reason:'다이아 구매의 완료·보유·실제 차감 기록을 함께 확인할 수 없습니다.'});
  }
  const purchaseSourceRecorded=transactions!==null||payment!==null;
  const purchases={status:items.length?'OBSERVED_CONFIRMED':purchaseSourceRecorded?'NO_CONFIRMED_PURCHASE_RECORDED':'NOT_RECORDED',items,
    furnitureCount:purchaseSourceRecorded?items.filter(x=>x.kind==='furniture').length:null,
    recipeCount:purchaseSourceRecorded?items.filter(x=>x.kind==='recipe').length:null,unconfirmedItems,
    note:'건수는 보유 확인과 연결된 구매 기록 수입니다. 상품 수량은 별도 기록되지 않아 미기록으로 표시합니다. 배치는 별도 기록이며 구매로 중복 계산하지 않습니다.'};

  const staffItems=[];
  const observations=stream?.available===true&&Array.isArray(stream.requiredStaffObservations)?stream.requiredStaffObservations:[];
  const ready=observations.filter(x=>x?.observationPhase==='STAGE_READY_BEFORE_FIRST_BOT_TICK').at(-1);
  const actual=object(ready?.requiredStaffSemantic?.actual);
  if(actual){
    for(const id of ['STAFF06','STAFF11']){
      if(actual[id+'Owned']!==true)continue;
      const roles=['Manager','Marketer'].filter(role=>actual[role]===id);
      staffItems.push({...named(names,id),level:nonnegative(actual[id+'Level']),placement:roles.length?roles.join(', '):null,
        evidence:{type:'STAGE_READY_REQUIRED_STAFF_SUBSET',observationPhase:'STAGE_READY_BEFORE_FIRST_BOT_TICK',sequence:integer(ready.sequence),utc:text(ready.utc),finalRoster:false}});
    }
  }
  const staff={status:'FINAL_ROSTER_NOT_RECORDED',items:staffItems,note:staffItems.length?'전체 최종 직원 명단은 미기록입니다. 아래 직원은 성장 시작 시점에 확인된 일부 직원이며, 전체 보유 직원이나 종료 시점 상태를 뜻하지 않습니다.':'전체 최종 직원 명단은 미기록입니다. 뽑기 기록이 없다는 이유로 보유 직원이 없다고 판단하지 않습니다.'};

  const drawEntries=entries.filter(x=>x?.kind==='STAFF_GACHA');
  const drawItems=drawEntries.map(row=>{
    const result=object(row.result),complete=row.status==='COMPLETED'&&result?.completed===true;
    const results=Array.isArray(result?.staff)?result.staff.map(x=>({...named(names,x?.id),rank:text(x?.rank),isNew:typeof x?.isNew==='boolean'?x.isNew:null,pandaTokenReward:nonnegative(x?.pandaTokenReward)})):null;
    const count=nonnegative(result?.resultCount),duplicate=results&&results.every(x=>x.isNew!==null)?results.filter(x=>x.isNew===false).length:null;
    return {transactionId:transactionId(row),kind:text(row.productId),status:text(row.status),completed:complete,cost:nonnegative(result?.costDiamonds),currency:'Dia',
      results,duplicate,reward:results?sum(results.map(x=>x.pandaTokenReward)):null,resultCount:count,
      evidence:{type:'LOCAL_COMMERCE_STAFF_GACHA',completionCount:nonnegative(result?.completionCount),resultListMatchesCount:results&&count!==null?results.length===count:null}};
  });
  const completed=drawItems.filter(x=>x.completed);
  const draws={status:payment?(drawItems.length?'OBSERVED':'NO_DRAW_REQUEST_RECORDED'):'NOT_RECORDED',items:drawItems,
    requestCount:payment?drawItems.length:null,completedCount:payment?completed.length:null,
    unitCount:payment?sum(completed.map(x=>x.resultCount)):null,
    note:'요청 횟수·완료 횟수·실제 결과 인원은 서로 다릅니다. 신규·중복·토큰 보상은 뽑기 결과에 기록된 범위이며 전체 직원 명단을 뜻하지 않습니다.'};
  return {growthGold,growthDiamonds,purchases,staff,draws};
}

module.exports={recordsForA7};
