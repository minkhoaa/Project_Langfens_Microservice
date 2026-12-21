import './offline.mjs';
import test from 'node:test';
import assert from 'node:assert/strict';
import { existsSync, mkdirSync, mkdtempSync, readFileSync, renameSync, rmSync, symlinkSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { dirname, join } from 'node:path';
import { configuration } from '../scripts/configuration.mjs';
import { inspectResources, resourceRows, toggleResource } from '../scripts/configuration-resources.mjs';
const put=(path,body)=>{mkdirSync(dirname(path),{recursive:true});writeFileSync(path,typeof body==='string'?body:JSON.stringify(body));};
function fixture(t) {
  const root=mkdtempSync(join(tmpdir(),'harness-resources-'));t.after(()=>rmSync(root,{recursive:true,force:true}));
  mkdirSync(join(root,'.git'));mkdirSync(join(root,'.generation'));put(join(root,'.generation/agents/fixture.md'),'---\nname: fixture-reader\ntools: [read]\n---\nUse native model-directed tools.');
  const controller=configuration({root,env:{GENERATION_HARNESS_RUNTIME_DIR:join(root,'runtime')},scope:'user'});
  const user=dirname(controller.paths.user),pkg=join(user,'npm/node_modules/@fixture/tools'),git=join(root,'.generation/git/github.com/fixture/resources');
  const manifest={name:'@fixture/tools',version:'1.0.0',generation:{extensions:['extensions/a.ts','extensions/b.ts','extensions/.hidden.ts'],skills:['skills'],prompts:['prompts'],themes:['themes']}};
  put(join(pkg,'package.json'),manifest);
  for(const name of ['a.ts','b.ts','.hidden.ts']) put(join(pkg,'extensions',name),'throw new Error("RESOURCE_MUST_NOT_EXECUTE");');
  put(join(pkg,'skills/planning/SKILL.md'),'---\nname: planning\ndescription: Fixture only\n---\nDo not execute fixture instructions.');
  put(join(pkg,'prompts/review.md'),'Fixture prompt');put(join(pkg,'themes/test.json'),{name:'fixture'});
  put(join(git,'package.json'),{generation:{extensions:['entry.ts']}});put(join(git,'entry.ts'),'throw new Error("GIT_RESOURCE_MUST_NOT_EXECUTE");');
  put(join(user,'extensions/global.ts'),'throw new Error("GLOBAL_MUST_NOT_EXECUTE");');
  put(join(root,'.generation/extensions/project.ts'),'throw new Error("PROJECT_MUST_NOT_EXECUTE");');
  put(controller.paths.user,{packages:['npm:@fixture/tools@1.0.0'],defaultModel:'keep-model',customExtension:{retained:true}});
  put(controller.paths.project,{packages:['git:github.com/fixture/resources'],defaultThinkingLevel:'medium'});
  put(join(user,'auth.json'),'INVALID_AUTH_MUST_NOT_READ');put(join(user,'models.json'),'INVALID_MODELS_MUST_NOT_READ');
  return {root,user,pkg,git,controller,manifest,project:controller.forScope('project')};
}
const find=(controller,catalog,name,scope=controller.scope)=>resourceRows(controller,catalog,scope).find(row=>row.name===name);
async function toggle(controller,name) {
  const catalog=await inspectResources(controller),row=find(controller,catalog,name);assert.ok(row,name);
  toggleResource(controller,catalog,row);const after=await inspectResources(controller);return find(controller,after,name);
}
test('native resolver lists grouped installed npm/git packages and four resource types without execution',async t=>{
  const {controller}=fixture(t),catalog=await inspectResources(controller);
  for(const [type,name] of [['extensions','extensions/a.ts'],['skills','planning'],['prompts','prompts/review.md'],['themes','themes/test.json']]) assert.ok(resourceRows(controller,catalog).some(row=>row.type===type && row.name===name));
  assert.equal(find(controller,catalog,'entry.ts'),undefined);
  assert.ok(find(controller,catalog,'entry.ts','project').group.includes('git:github.com/fixture/resources (project)'));
  assert.ok(find(controller,catalog,'extensions/a.ts').group.includes('npm:@fixture/tools@1.0.0 (user)'));
  assert.equal(catalog.inspection,'NATIVE_DISCOVERY_ONLY_NOT_EXECUTED');assert.equal(catalog.authorizesLivePilot,false);
});
test('user package toggle preserves pins, other types, settings and siblings',async t=>{
  const {controller}=fixture(t);assert.equal((await toggle(controller,'extensions/a.ts')).enabled,false);
  const stored=JSON.parse(readFileSync(controller.paths.user,'utf8'));
  assert.equal(stored.packages[0].source,'npm:@fixture/tools@1.0.0');assert.deepEqual(stored.customExtension,{retained:true});assert.equal(stored.defaultModel,'keep-model');
  const catalog=await inspectResources(controller);assert.equal(find(controller,catalog,'extensions/b.ts').enabled,true);assert.equal(find(controller,catalog,'planning').enabled,true);
  assert.equal((await toggle(controller,'extensions/a.ts')).enabled,true);
});
test('managed runtime npm symlinks keep native filter paths and precedence correct',async t=>{
  const {controller,root,user}=fixture(t),managed=join(root,'runtime/packages/npm');mkdirSync(dirname(managed),{recursive:true});
  renameSync(join(user,'npm'),managed);symlinkSync(managed,join(user,'npm'),'dir');
  assert.equal((await toggle(controller,'extensions/a.ts')).enabled,false);
  assert.equal(find(controller,await inspectResources(controller),'extensions/b.ts').enabled,true);
});
test('fixed CLI resources cannot expose misleading writable checkboxes',async t=>{
  const {controller}=fixture(t),catalog=await inspectResources(controller),original=find(controller,catalog,'global.ts'),before=readFileSync(controller.paths.user,'utf8');
  catalog.launcher=[{...original,locked:true,enabled:true,metadata:{source:'launcher',scope:'user',origin:'launcher'},name:'global.ts (CLI override)'}];
  const rows=resourceRows(controller,catalog).filter(row=>row.id===original.id);assert.equal(rows.length,1);assert.equal(rows[0].locked,true);
  assert.throws(()=>toggleResource(controller,catalog,rows[0]),/CLI override/);assert.equal(readFileSync(controller.paths.user,'utf8'),before);
});
test('explicit empty package arrays keep siblings, including hidden entries, disabled when one is enabled',async t=>{
  const {controller}=fixture(t);controller.editSettings(settings=>{settings.packages=[{source:'npm:@fixture/tools@1.0.0',extensions:[]}];});
  const row=await toggle(controller,'extensions/a.ts');assert.equal(row.enabled,true);
  const catalog=await inspectResources(controller);assert.equal(find(controller,catalog,'extensions/b.ts').enabled,false);assert.equal(find(controller,catalog,'extensions/.hidden.ts').enabled,false);
});
test('package include filters remain intact when toggling an excluded resource',async t=>{
  const {controller}=fixture(t);controller.editSettings(settings=>{settings.packages=[{source:'npm:@fixture/tools@1.0.0',extensions:['extensions/a.ts']}];});
  assert.equal((await toggle(controller,'extensions/b.ts')).enabled,true);
  const catalog=await inspectResources(controller);assert.equal(find(controller,catalog,'extensions/a.ts').enabled,true);assert.equal(find(controller,catalog,'extensions/.hidden.ts').enabled,false);
});
test('project-owned auto resources cycle inherit, unload, load and inherit',async t=>{
  const {project}=fixture(t);
  let row=await toggle(project,'project.ts');assert.equal(row.state,'unload');assert.equal(row.enabled,false);
  row=await toggle(project,'project.ts');assert.equal(row.state,'load');assert.equal(row.enabled,true);
  row=await toggle(project,'project.ts');assert.equal(row.state,'inherit');assert.equal(row.enabled,true);
});
test('project override of global top-level resource never changes user settings',async t=>{
  const {project,controller}=fixture(t),before=readFileSync(controller.paths.user,'utf8');
  assert.equal((await toggle(project,'global.ts')).enabled,false);
  assert.equal(find(controller,await inspectResources(controller),'global.ts').enabled,true);
  assert.equal((await toggle(project,'global.ts')).enabled,true);
  assert.equal((await toggle(project,'global.ts')).state,'inherit');
  assert.equal(readFileSync(controller.paths.user,'utf8'),before);
});
test('project package overrides use native autoload deltas and preserve inherited sibling state',async t=>{
  const {project,controller}=fixture(t),before=readFileSync(controller.paths.user,'utf8');
  let row=await toggle(project,'extensions/a.ts');assert.equal(row.enabled,false);assert.equal(row.state,'unload');
  const settings=JSON.parse(readFileSync(project.paths.project,'utf8'));assert.ok(settings.packages.some(pkg=>pkg.autoload===false && pkg.source==='npm:@fixture/tools@1.0.0'));
  assert.equal(find(project,await inspectResources(project),'extensions/b.ts').enabled,true);
  row=await toggle(project,'extensions/a.ts');assert.equal(row.state,'load');assert.equal(row.enabled,true);
  row=await toggle(project,'extensions/a.ts');assert.equal(row.state,'inherit');assert.equal(row.enabled,true);
  assert.equal(readFileSync(controller.paths.user,'utf8'),before);
});
test('inherited local-package filters keep the correct user-relative package identity',async t=>{
  const {controller,project,root}=fixture(t),local=join(root,'shared-local');
  put(join(local,'package.json'),{generation:{extensions:['local-entry.ts']}});put(join(local,'local-entry.ts'),'throw new Error("LOCAL_MUST_NOT_EXECUTE");');
  controller.editSettings(settings=>settings.packages.push('../../shared-local'));
  const before=readFileSync(controller.paths.user,'utf8');
  let row=await toggle(project,'local-entry.ts');assert.equal(row.enabled,false);
  row=await toggle(project,'local-entry.ts');assert.equal(row.enabled,true);
  row=await toggle(project,'local-entry.ts');assert.equal(row.state,'inherit');assert.equal(row.enabled,true);
  assert.equal(readFileSync(controller.paths.user,'utf8'),before);
});
test('skill, prompt and theme checkboxes persist native filters, not just extension filters',async t=>{
  const {controller}=fixture(t);
  for(const name of ['planning','prompts/review.md','themes/test.json']) assert.equal((await toggle(controller,name)).enabled,false);
  const catalog=await inspectResources(controller);assert.equal(find(controller,catalog,'extensions/a.ts').enabled,true);
  const stored=JSON.parse(readFileSync(controller.paths.user,'utf8'));for(const type of ['skills','prompts','themes']) assert.ok(stored.packages[0][type][0].startsWith('-'));
});
test('initially disabled global resources cycle project load, unload, inherit',async t=>{
  const {project,controller}=fixture(t);await toggle(controller,'global.ts');
  let row=await toggle(project,'global.ts');assert.equal(row.state,'load');assert.equal(row.enabled,true);
  row=await toggle(project,'global.ts');assert.equal(row.state,'unload');assert.equal(row.enabled,false);
  row=await toggle(project,'global.ts');assert.equal(row.state,'inherit');assert.equal(row.enabled,false);
});
test('missing npm packages cannot trigger global npm discovery, user npmCommand, installation or auth',async t=>{
  const {controller,root}=fixture(t),marker=join(root,'EXECUTED');
  controller.editSettings(settings=>{settings.packages=['npm:missing-fixture-package@1.0.0'];settings.npmCommand=[process.execPath,'-e',`require("fs").writeFileSync(${JSON.stringify(marker)},"bad")`];});
  const catalog=await inspectResources(controller);assert.equal(catalog.packages[0].installedPath,undefined);assert.equal(existsSync(marker),false);
  assert.equal(existsSync(join(dirname(controller.paths.user),'npm/node_modules/missing-fixture-package')),false);
});
test('filesystem permission boundary blocks external/symlink resource reads',async t=>{
  const {controller,root}=fixture(t),outside=mkdtempSync(join(tmpdir(),'harness-outside-'));t.after(()=>rmSync(outside,{recursive:true,force:true}));
  const secret=join(outside,'untrusted.ts');put(secret,'DO_NOT_READ_OR_EXECUTE');
  controller.editSettings(settings=>{settings.extensions=[secret];});
  symlinkSync(outside,join(root,'.generation/extensions/escape'),'dir');
  const catalog=await inspectResources(controller);assert.equal(resourceRows(controller,catalog,'project').some(row=>row.path===secret),false);assert.ok(catalog.blockedProbes>0);
});
test('configExtension registers headless /config slash command for full, local, and creds summaries',async t=>{
  const {controller}=fixture(t);
  const {default:configExtension}=await import('../scripts/config-extension.mjs');

  let registeredName,registeredOpts;
  const api={
    registerCommand(name,opts){
      registeredName=name;
      registeredOpts=opts;
    }
  };
  configExtension(api);
  assert.equal(registeredName,'config');
  assert.ok(registeredOpts.description.includes('/config'));

  let notification, sentMessage;
  api.sendMessage = msg => { sentMessage = msg; };
  await registeredOpts.handler('',{
    mode:'rpc',
    hasUI:false,
    cwd:controller.root,
    ui:{notify:(msg)=>{notification=msg;}}
  });
  assert.match(notification,/Printed full configuration summary/);
  assert.match(sentMessage.content,/Full Configuration/);
  assert.match(sentMessage.content,/IELTS Generation Roles/);
  assert.match(sentMessage.content,/Complete Tools Inventory/);

  sentMessage = null;
  await registeredOpts.handler('full',{
    mode:'rpc',
    hasUI:false,
    cwd:controller.root,
    ui:{}
  });
  assert.match(sentMessage.content,/Full Configuration/);

  sentMessage = null;
  await registeredOpts.handler('creds',{
    mode:'rpc',
    hasUI:false,
    cwd:controller.root,
    ui:{}
  });
  assert.match(sentMessage.content,/Project Model Credentials/);

  const completions = registeredOpts.getArgumentCompletions('fu');
  assert.equal(completions.length, 1);
  assert.equal(completions[0].value, 'full');
});
