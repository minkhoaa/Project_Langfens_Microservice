import '../../../test/offline.mjs';
import test from 'node:test';
import assert from 'node:assert/strict';
import { EventEmitter } from 'node:events';
import { PassThrough } from 'node:stream';
import { safeFetch, validateUrl, resolveAndValidateHost, isPrivateOrRestrictedIp, retrieveSource, createSourceRetrievalTools } from '../source-retrieval.ts';

const dns=async()=>[{address:'93.184.216.34',family:4}];
const fetchText=async()=>new Response('fixture',{headers:{'content-type':'text/plain'}});
function requestMock(responses,seen){
  return (url,options,callback)=>{
    const req=new EventEmitter();
    req.end=()=>queueMicrotask(()=>{
      options.lookup(url.hostname,{all:false},(error,address,family)=>{
        assert.equal(error,null);seen.push({host:url.hostname,address,family,pooled:options.agent,encoding:options.headers['accept-encoding']});
        options.lookup(url.hostname,{all:true},(error,records)=>assert.deepEqual(records,[{address,family}]));
        const response=responses.shift();const incoming=new PassThrough();incoming.statusCode=response.status??200;incoming.headers=response.headers??{'content-type':'text/plain'};
        callback(incoming);incoming.end(response.body??'offline fixture');
      });
    });return req;
  };
}

test('actual pinned transport never re-resolves hostname and preserves original TLS/Host identity',{timeout:3000},async()=>{
  let resolutions=0;const seen=[];
  const result=await safeFetch('https://allowed.example.org/paper',{
    allowedHosts:['allowed.example.org'],
    dnsResolver:async()=>{resolutions++;return [{address:resolutions===1?'93.184.216.34':'127.0.0.1',family:4}];},
    requestFn:requestMock([{}],seen),
  });
  assert.equal(result.ok,true);assert.equal(resolutions,1);
  assert.deepEqual(seen,[{host:'allowed.example.org',address:'93.184.216.34',family:4,pooled:false,encoding:'identity'}]);
});

test('pinned transport validates every redirect host and DNS result, never inherits authorization',{timeout:3000},async()=>{
  const seen=[];
  const result=await safeFetch('https://allowed.example.org/start',{
    allowedHosts:['allowed.example.org','second.example.org'],
    dnsResolver:async host=>[{address:host==='allowed.example.org'?'93.184.216.34':'10.0.0.1',family:4}],
    requestFn:requestMock([{status:302,headers:{location:'https://second.example.org/secret'}}],seen),
  });
  assert.equal(result.ok,false);assert.match(result.error,/SSRF/);assert.equal(seen.length,1);
  const blocked=await safeFetch('https://allowed.example.org/start',{allowedHosts:['allowed.example.org'],dnsResolver:dns,
    requestFn:requestMock([{status:302,headers:{location:'https://unapproved.example.org/secret'}}],[])});
  assert.equal(blocked.error,'SOURCE_HOST_NOT_AUTHORIZED');
});

test('mixed answers, invalid DNS records, IPv4 encodings and IPv6 transition/special ranges fail closed',async()=>{
  for(const address of ['10.1.2.3','::1','::ffff:10.1.2.3','not-an-IP','fe80::1%eth0']){
    const result=await resolveAndValidateHost('allowed.example.org',async()=>[{address:'93.184.216.34',family:4},{address,family:6}]);
    assert.equal(result.valid,false,address);
  }
  for(const url of ['http://2130706433/','http://0177.0.0.1/','http://0x7f000001/','http://127.1/','http://[::ffff:7f00:1]/'])assert.equal(validateUrl(url).valid,false,url);
  for(const ip of ['64:ff9b:1::a00:1','2002:a00:1::','2001::a00:1','2001:10::1','2001:20::1','100::1','3fff::1','::ffff:8.8.8.8','::8.8.8.8','not-an-IP'])assert.equal(isPrivateOrRestrictedIp(ip).restricted,true,ip);
  for(const ip of ['8.8.8.8','2606:4700:4700::1111'])assert.equal(isPrivateOrRestrictedIp(ip).restricted,false,ip);
});

test('whole-operation deadline covers noncooperative headers, DNS, body and cleanup',{timeout:3000},async()=>{
  for(const phase of ['dns','headers','body']){
    let cancelled=false;
    const response=new Response(new ReadableStream({pull:()=>new Promise(()=>{}),cancel(){cancelled=true;return new Promise(()=>{});}}),{headers:{'content-type':'text/plain'}});
    const start=Date.now();
    const result=await safeFetch('https://allowed.example.org/paper',{
      timeoutMs:25,dnsResolver:phase==='dns'?async()=>new Promise(()=>{}):dns,
      fetchFn:phase==='headers'?async()=>new Promise(()=>{}):async()=>response,
    });
    assert.equal(result.error,'FETCH_TIMEOUT_OR_CANCELLED',phase);assert.ok(Date.now()-start<500,phase);
    if(phase==='body')assert.equal(cancelled,true);
  }
});

test('pre-abort and cancellation during streaming are prompt and cancel the reader',{timeout:3000},async()=>{
  const pre=AbortSignal.abort();let touched=false;
  const preResult=await safeFetch('https://allowed.example.org/',{signal:pre,dnsResolver:async()=>{touched=true;return dns();},fetchFn:fetchText});
  assert.equal(preResult.error,'FETCH_TIMEOUT_OR_CANCELLED');assert.equal(touched,false);
  const controller=new AbortController();let cancelled=false;
  const result=await safeFetch('https://allowed.example.org/',{signal:controller.signal,dnsResolver:dns,fetchFn:async()=>{
    setTimeout(()=>controller.abort(),15);
    return new Response(new ReadableStream({pull:()=>new Promise(()=>{}),cancel(){cancelled=true;}}),{headers:{'content-type':'text/plain'}});
  }});
  assert.equal(result.error,'FETCH_TIMEOUT_OR_CANCELLED');assert.equal(cancelled,true);
});

test('stream byte cap ignores false Content-Length and cancels on rejection',{timeout:3000},async()=>{
  let chunks=0,cancelled=false;
  const result=await safeFetch('https://allowed.example.org/',{dnsResolver:dns,maxDownloadBytes:1000,fetchFn:async()=>new Response(new ReadableStream({
    pull(c){chunks++;c.enqueue(new Uint8Array(400));},cancel(){cancelled=true;},
  }),{headers:{'content-type':'text/plain','content-length':'1'}})});
  assert.match(result.error,/RESPONSE_SIZE_EXCEEDED/);assert.equal(cancelled,true);assert.ok(chunks<10);
});

test('safe MIME, redirect, resolver, network and stream errors never leak exception details',{timeout:3000},async()=>{
  for(const type of ['', 'text/javascript','text/css','application/octet-stream']){
    const result=await safeFetch('https://allowed.example.org/',{dnsResolver:dns,fetchFn:async()=>new Response(new Uint8Array([1]),{headers:type?{'content-type':type}:{}})});
    assert.equal(result.error,'UNSUPPORTED_CONTENT_TYPE');
  }
  const cases=[
    {dnsResolver:async()=>{throw Error('SECRET.internal');},fetchFn:fetchText},
    {dnsResolver:dns,fetchFn:async()=>{throw Error('SECRET.internal');}},
    {dnsResolver:dns,fetchFn:async()=>new Response(null,{status:302,headers:{location:'https://['}})},
    {dnsResolver:dns,fetchFn:async()=>new Response(new ReadableStream({pull(c){c.error(Error('SECRET.internal'));}}),{headers:{'content-type':'text/plain'}})},
  ];
  for(const options of cases){const result=await safeFetch('https://allowed.example.org/',options);assert.equal(result.ok,false);assert.ok(!JSON.stringify(result).includes('SECRET'));}
});

test('hard limits cannot be bypassed through NaN Infinity negative or oversized options',async()=>{
  for(const options of [{maxDownloadBytes:NaN},{maxDownloadBytes:Infinity},{maxDownloadBytes:3*1024*1024},{timeoutMs:Infinity},{maxRedirects:-1}]){
    const result=await safeFetch('https://allowed.example.org/',{...options,dnsResolver:dns,fetchFn:fetchText});assert.equal(result.error,'INVALID_RETRIEVAL_LIMITS');
  }
});

test('mock fixtures never perform DNS, and a cancelled native source call cannot return VERIFIED',async()=>{
  const fixture=await retrieveSource({url:'https://www.science.org/doi/10.1126/science.abf1234',dnsResolver:async()=>{throw Error('must not resolve');}});
  assert.equal(fixture.provenance.environment,'offline-fixture');
  const cancelled=await createSourceRetrievalTools()[0].execute('cancelled',{query:'mangrove'},AbortSignal.abort());
  assert.equal(cancelled.isError,true);assert.equal(cancelled.details.status,'FAILED');
});
