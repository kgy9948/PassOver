package com.namulabs.sharenow

import androidx.compose.foundation.layout.*
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.verticalScroll
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.outlined.*
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext

/** 보내기 화면에 적어 둔 묶음 이름 · 메모 */
object Bundle1 {
    val open = mutableStateOf(false); val title = mutableStateOf(""); val note = mutableStateOf(""); val folder = mutableStateOf(true)
    /** 꺼내고 비움. '폴더에 담기' 면 이름 앞에 폴더를 붙임 (옛 버전도 폴더째 받을 줄 앎) */
    /** '폴더에 담기' 면 앞에 붙일 폴더 */
    fun prefix() = oneLine(title.value, 80).let { if (it != null && folder.value) safeName(it) + "/" else "" }
    fun take(its: List<SharedItem>): Triple<List<SharedItem>, String?, String?> {
        if (its.isEmpty()) return Triple(its, null, null)
        val t = oneLine(title.value, 80); val n = clipText(note.value, 1000); val d = if (t != null && folder.value) safeName(t) + "/" else ""
        open.value = false; title.value = ""; note.value = ""
        return Triple(if (d.isEmpty()) its else its.map { SharedItem(it.uri, d + it.name, it.size, it.mime) }, t, n)
    }
}

@Composable
internal fun BundleFields() {
    var open by Bundle1.open
    if (!open) { Btn(L("묶음 이름 · 메모 붙이기", "Add a name and note"), Icons.Outlined.StickyNote2) { open = true }; return }
    OutlinedTextField(Bundle1.title.value, { Bundle1.title.value = it.take(80) }, Modifier.fillMaxWidth(), label = { Text(L("묶음 이름 (예: 여름 여행)", "Bundle name (e.g. Summer trip)")) }, singleLine = true, shape = RoundedCornerShape(11.dp))
    OutlinedTextField(Bundle1.note.value, { Bundle1.note.value = it.take(1000) }, Modifier.fillMaxWidth(), label = { Text(L("메모 (받는 쪽에 함께 보임)", "Note (shown to the receiver)")) }, maxLines = 3, shape = RoundedCornerShape(11.dp))
    Toggle(L("이 이름의 폴더에 담기", "Put into a folder of this name"), null, Bundle1.folder.value) { Bundle1.folder.value = it }
    TextButton({ open = false; Bundle1.title.value = ""; Bundle1.note.value = "" }) { Text(L("빼기", "Remove")) }
}

/** 보안 업데이트 뒤 한 번: 짝지은 기기 살펴보기 */
@Composable
internal fun LookCard() {
    val p = LP.current
    if (Store.pairsLooked.value || Store.trusted.isEmpty()) return
    NowCard(L("짝지은 기기를 확인해 주세요", "Please look through your paired devices"), L("이번 업데이트는 중요한 보안 문제를 고쳤습니다. 아래 기기는 묻지 않고 이 폰으로 보낼 수 있습니다. 모르는 기기가 있으면 짝을 푸세요.", "This update fixes an important security problem. The devices below can send to this phone without asking. Forget any you don't recognise.")) {
        Store.trusted.toList().forEach { t -> Row(verticalAlignment = Alignment.CenterVertically) {
            Column(Modifier.weight(1f)) { Text(t.name, color = p.text, fontWeight = FontWeight.SemiBold); t.addr?.let { Sub(L("짝지을 때 주소 ", "Address when paired ") + it) } }
            TextButton({ Store.trusted.removeAll { it.id == t.id }; Store.save() }) { Text(L("풀기", "Forget"), color = p.danger) } } }
        Btn(L("확인했습니다", "I've checked them"), primary = true) { Store.looked() }
    }
}

/** 받을 기기가 꺼져 있을 때: 맡길 기기를 고르거나, 이 폰이 기다렸다 보냄 (null) */
@Composable
internal fun KeepDialog(to: Trusted, l: List<Target>, close: () -> Unit, pick: (Target?) -> Unit) = AlertDialog(onDismissRequest = close, title = { Text(L("${to.name} 이(가) 지금 보이지 않습니다", "${to.name} isn't visible right now")) },
    text = { Column(Modifier.verticalScroll(rememberScrollState()), verticalArrangement = Arrangement.spacedBy(8.dp)) {
        Text(L("맡기면 지금 보내 두고 그 기기가 켜질 때 전해 주므로, 이 폰은 꺼도 됩니다. 맡은 기기에는 파일이 그대로 놓입니다.", "If you leave it with another device, it is sent there now and handed over later, so this phone can be switched off. The files lie on that device as they are."))
        l.forEach { k -> Btn(L("${k.name} 에 맡기기", "Leave it with ${k.name}"), Icons.Outlined.MoveToInbox, primary = true, modifier = Modifier.fillMaxWidth()) { pick(k) } }
        Btn(L("이 폰이 기다렸다 보내기", "Wait here and send"), Icons.Outlined.Schedule, modifier = Modifier.fillMaxWidth()) { pick(null) } } },
    confirmButton = {}, dismissButton = { TextButton(close) { Text(L("그만두기", "Cancel")) } })

/** 켜지면 보낼 것 */
@Composable
internal fun WaitCard() {
    val ctx = LocalContext.current; val p = LP.current
    if (Waits.items.isEmpty()) return
    NowCard(L("켜지면 보낼 것", "Waiting to send"), L("받기가 켜져 있는 동안 상대 기기를 살피다가 켜지면 보냅니다. 파일은 복사해 두지 않으니 그대로 두세요.", "While receiving is on, PassOver watches for the other device and sends when it comes on. Files are not copied, so leave them in place.")) {
        Waits.items.toList().forEach { w -> val busy = w.id in Waits.sending
            Column {
                Text("${w.label} → ${w.peerName}", color = p.text, fontWeight = FontWeight.SemiBold, maxLines = 1, overflow = TextOverflow.Ellipsis)
                Text(if (busy) L("보내는 중", "Sending") else Waits.text(w), fontSize = 13.sp, color = if (w.hold.isEmpty()) p.sub else p.danger)
                if (!busy) Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                    when (w.hold) { "changed" -> L("바뀐 대로 보내기", "Send the new version"); "gone" -> L("남은 것만 보내기", "Send what is left"); "no" -> L("다시 해 보기", "Try again"); else -> null }?.let { t -> Btn(t, primary = true) { Waits.takeAsIs(ctx, w) } }
                    if (w.hold == "old") { val on = Node.peers.firstOrNull { it.id == w.peer }; Btn(L("지금 보내기", "Send now"), primary = true, enabled = on != null) {
                        Waits.remove(ctx, w); Sends.start(ctx, listOf(Target(w.peer, w.peerName, on!!.base)), w.files.map { SharedItem(android.net.Uri.parse(it.uri), it.name, it.size, it.mime) }, w.text, w.title, w.note) } }
                    TextButton({ Waits.remove(ctx, w) }) { Text(L("빼기", "Remove")) }
                }
            }
        }
    }
}

/** 보낸 것 거두기: 먼저 몇 개나 되는지 묻고, 시키면 거둠 */
@Composable
internal fun RecallDialog(h: Hist, close: () -> Unit) {
    val ctx = LocalContext.current; val scope = rememberCoroutineScope()
    var r by remember { mutableStateOf<RecallResult?>(null) }; var msg by remember { mutableStateOf<String?>(null) }; var busy by remember { mutableStateOf(true) }
    suspend fun ask(take: Boolean) {
        busy = true
        try {
            val x = withContext(Dispatchers.IO) { val paired = Store.trusted.any { it.id == h.peerId }; val base = if (paired) Route.find(ctx, h.peerId!!, listOf(h.base))?.base else h.base
                Client.recall(base ?: throw java.io.IOException(L("상대 기기에 닿지 않습니다. 켜져 있어야 거둘 수 있습니다.", "The other device can't be reached. It has to be on to take files back.")), h.peerId, h.xid!!, h.token!!, take) }
            if (take) { History.update(ctx, h.xid!!, true) { it.with(state = if (x.taken > 0) L("${x.taken}개를 거둠", "Took back ${x.taken}") else it.state, canTake = false) }
                msg = if (x.taken > 0) L("${h.peer} 에서 ${x.taken}개를 지웠습니다. 상대에게도 거두었다고 알렸습니다.", "${x.taken} removed from ${h.peer}. They were told about it.") else L("그사이 거둘 수 있는 것이 없어졌습니다.", "Meanwhile nothing was left to take back.") } else r = x
        } catch (e: Exception) { msg = e.message ?: e.javaClass.simpleName }
        busy = false
    }
    LaunchedEffect(h) { ask(false) }
    val x = r
    AlertDialog(onDismissRequest = close, title = { Text(L("보낸 것 거두기", "Take back what you sent")) }, text = { Column(verticalArrangement = Arrangement.spacedBy(6.dp)) {
        Text("${h.title} → ${h.peer}", fontWeight = FontWeight.SemiBold)
        when {
            msg != null -> Text(msg!!); x == null || busy -> LinearProgressIndicator(Modifier.fillMaxWidth())
            x.off -> Text(L("상대 기기에서 거두기를 꺼 두었습니다. 거둘 수 없습니다.", "Taking back is switched off on the other device.")); x.late -> Text(L("보낸 지 하루가 지나 거둘 수 없습니다.", "More than a day has passed, so nothing can be taken back."))
            else -> { Text(if (x.taken > 0) L("• ${x.taken}개는 아직 열지 않아 거둘 수 있습니다 (상대 기기에서 지웁니다)", "• ${x.taken} not opened yet: can be taken back (deleted on the other device)") else L("• 거둘 수 있는 파일이 없습니다", "• No file can be taken back"))
                if (x.opened > 0) Text(L("• ${x.opened}개는 이미 열어 보았습니다", "• ${x.opened} already opened")); if (x.changed > 0) Text(L("• ${x.changed}개는 받은 뒤 고쳤습니다", "• ${x.changed} edited since")); if (x.gone > 0) Text(L("• ${x.gone}개는 옮기거나 지워 그 자리에 없습니다", "• ${x.gone} moved or deleted there"))
                Sub(L("PassOver 로 열었는지만 알 수 있습니다. 다른 앱에서 보았거나 다른 곳에 복사해 둔 것은 알 수도, 거둘 수도 없습니다.", "Only opening through PassOver is known. If it was viewed in another app or copied elsewhere, PassOver can neither tell nor undo that.")) }
        } } },
        confirmButton = { if (msg == null && !busy && x != null && !x.off && !x.late && x.taken > 0) Button({ scope.launch { ask(true) } }) { Text(L("${x.taken}개 거두기", "Take back ${x.taken}")) } },
        dismissButton = { TextButton(close) { Text(if (msg != null || (x != null && x.taken == 0)) L("닫기", "Close") else L("그만두기", "Cancel")) } })
}

/** 받을 자리 규칙 */
@Composable
internal fun RulesCard() {
    val p = LP.current; var edit by remember { mutableStateOf<Int?>(null) }
    NowCard(L("받을 자리 규칙", "Where things go"), L("종류나 보낸 기기에 따라 저장 위치 안의 다른 폴더 · 다른 이름으로 담습니다. 위에서부터 처음 맞는 규칙 하나만 씁니다.", "Put files into another folder or name inside the save location, by kind or sender. The first rule that fits is used.")) {
        Store.rules.toList().forEachIndexed { i, r -> Row(verticalAlignment = Alignment.CenterVertically) {
            Checkbox(r.on, { Store.rules[i] = r.copy(on = it); Store.save() })
            Column(Modifier.weight(1f)) { Text(SaveRule.kindName(r.kind) + (if (r.from.isNotEmpty()) " · " + r.fromName else "") + if (r.has.isNotEmpty()) " · '${r.has}'" else "", color = p.text); Sub("→ " + r.dir.ifEmpty { L("저장 위치", "save location") } + if (r.name.isNotEmpty()) " · " + r.name else "") }
            if (i > 0) IconButton({ Store.rules.removeAt(i); Store.rules.add(i - 1, r); Store.save() }) { Icon(Icons.Outlined.ArrowUpward, L("위로", "Move up"), tint = p.sub) }
            IconButton({ edit = i }) { Icon(Icons.Outlined.Edit, L("고치기", "Edit"), tint = p.sub) }
        } }
        Btn(L("규칙 더하기", "Add a rule"), Icons.Outlined.Add) { edit = -1 }
    }
    edit?.let { i -> RuleDialog(Store.rules.getOrNull(i), { edit = null }, { r -> if (r == null) Store.rules.removeAt(i) else if (i < 0) Store.rules += r else Store.rules[i] = r; Store.save(); edit = null }) }
}

@OptIn(ExperimentalLayoutApi::class)
@Composable
private fun RuleDialog(r0: SaveRule?, close: () -> Unit, done: (SaveRule?) -> Unit) {
    var r by remember { mutableStateOf(r0 ?: SaveRule(dir = L("사진", "Pictures"))) }; val shape = RoundedCornerShape(11.dp)
    AlertDialog(onDismissRequest = close, title = { Text(L("받을 자리 규칙", "Save rule")) }, text = { Column(Modifier.heightIn(max = 480.dp).verticalScroll(rememberScrollState()), verticalArrangement = Arrangement.spacedBy(8.dp)) {
        FlowRow(horizontalArrangement = Arrangement.spacedBy(6.dp)) { SaveRule.kinds.forEach { k -> FilterChip(r.kind == k, { r = r.copy(kind = k) }, { Text(SaveRule.kindName(k)) }) } }
        if (Store.trusted.isNotEmpty()) FlowRow(horizontalArrangement = Arrangement.spacedBy(6.dp)) { FilterChip(r.from.isEmpty(), { r = r.copy(from = "", fromName = "") }, { Text(L("모든 기기", "Any device")) }); Store.trusted.forEach { t -> FilterChip(r.from == t.id, { r = r.copy(from = t.id, fromName = t.name) }, { Text(t.name) }) } }
        OutlinedTextField(r.has, { r = r.copy(has = it) }, Modifier.fillMaxWidth(), label = { Text(L("이름에 든 말 (선택)", "Name contains (optional)")) }, singleLine = true, shape = shape)
        OutlinedTextField(r.dir, { r = r.copy(dir = it) }, Modifier.fillMaxWidth(), label = { Text(L("저장 위치 안의 폴더", "Folder in the save location")) }, singleLine = true, shape = shape)
        OutlinedTextField(r.name, { r = r.copy(name = it) }, Modifier.fillMaxWidth(), label = { Text(L("이름 틀 (선택)", "Name pattern (optional)")) }, singleLine = true, shape = shape)
        FlowRow(horizontalArrangement = Arrangement.spacedBy(6.dp)) { (if (L("k", "e") == "k") listOf("{이름}", "{날짜}", "{기기}", "{년}/", "{월}/") else listOf("{name}", "{date}", "{from}", "{year}/", "{month}/")).forEach { k -> SuggestionChip({ r = r.copy(name = r.name + k) }, { Text(k) }) } }
        val (sub, n) = SaveRule.fill(r.name, when (r.kind) { "video" -> "VID_1203.mp4"; "audio" -> "Recording 3.m4a"; "doc" -> "Quote.pdf"; "zip" -> "backup.zip"; "app" -> "tool.apk"; else -> "IMG_2041.jpg" }, r.fromName.ifEmpty { "PC" })
        Text(L("예: ", "Example: ") + listOf(safeRelDir(r.dir + "/x"), sub, n).filter { it.isNotEmpty() }.joinToString("/"), color = LP.current.accent, fontSize = 13.sp)
        Sub(L("폴더째 온 것은 흩어지지 않게 '모든 파일' 규칙에만 맞고 이름도 바꾸지 않습니다.", "Whole folders stay together: only 'Any file' rules apply to them, and names are kept."))
        if (r0 != null) TextButton({ done(null) }) { Text(L("이 규칙 지우기", "Delete this rule"), color = LP.current.danger) }
    } }, confirmButton = { Button({ done(r.copy(has = r.has.trim(), dir = safeRelDir(r.dir + "/x"), name = r.name.trim())) }, enabled = r.dir.isNotBlank() || r.name.isNotBlank()) { Text(L("저장", "Save")) } }, dismissButton = { TextButton(close) { Text(L("그만두기", "Cancel")) } })
}
