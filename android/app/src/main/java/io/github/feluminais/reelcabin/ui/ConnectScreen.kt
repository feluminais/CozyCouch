package io.github.feluminais.reelcabin.ui

import android.content.Context
import android.content.Intent
import android.provider.Settings
import androidx.activity.compose.BackHandler
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.consumeWindowInsets
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.imePadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.Button
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Scaffold
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.text.input.KeyboardType
import androidx.compose.ui.text.input.PasswordVisualTransformation
import androidx.compose.ui.unit.dp
import androidx.core.net.toUri
import androidx.lifecycle.Lifecycle
import androidx.lifecycle.compose.LifecycleEventEffect
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import com.google.mlkit.vision.barcode.common.Barcode
import com.google.mlkit.vision.codescanner.GmsBarcodeScannerOptions
import com.google.mlkit.vision.codescanner.GmsBarcodeScanning
import io.github.feluminais.reelcabin.R
import io.github.feluminais.reelcabin.connect.AndroidLocalNetwork
import io.github.feluminais.reelcabin.connect.ConnectEvent
import io.github.feluminais.reelcabin.connect.ConnectMessage
import io.github.feluminais.reelcabin.connect.ConnectStep
import io.github.feluminais.reelcabin.connect.ConnectViewModel
import io.github.feluminais.reelcabin.connect.Form
import io.github.feluminais.reelcabin.connect.FoundServer
import io.github.feluminais.reelcabin.connect.Nearby
import io.github.feluminais.reelcabin.connect.Notice
import io.github.feluminais.reelcabin.ui.connect.InviteSection
import io.github.feluminais.reelcabin.ui.connect.NearbySection
import io.github.feluminais.reelcabin.ui.connect.NoticeView
import io.github.feluminais.reelcabin.ui.connect.noticeText
import kotlinx.coroutines.flow.onSubscription

/** Joining a library: a nearby server and its code, or an invite; then a password. */
// An invite is always a QR code, so the scanner looks for nothing else.
private val ScanQrOnly = GmsBarcodeScannerOptions.Builder()
    .setBarcodeFormats(Barcode.FORMAT_QR_CODE)
    .build()

@Composable
public fun ConnectScreen(viewModel: ConnectViewModel, modifier: Modifier = Modifier) {
    val step by viewModel.step.collectAsStateWithLifecycle()
    val nearby by viewModel.nearby.collectAsStateWithLifecycle()
    val form by viewModel.form.collectAsStateWithLifecycle()
    val busy by viewModel.busy.collectAsStateWithLifecycle()
    val notice by viewModel.notice.collectAsStateWithLifecycle()
    val serverName by viewModel.serverName.collectAsStateWithLifecycle()

    val context = LocalContext.current
    val askLocalNetwork = rememberLauncherForActivityResult(ActivityResultContracts.RequestPermission()) { granted ->
        viewModel.onLocalNetworkAnswer(granted)
    }
    LaunchedEffect(viewModel) {
        // Opened once listening, so the first ask can't be sent before anyone hears it.
        viewModel.events.onSubscription { viewModel.onOpened() }.collect { event ->
            when (event) {
                ConnectEvent.AskLocalNetwork -> askLocalNetwork.launch(AndroidLocalNetwork.PERMISSION)
            }
        }
    }

    val canGoBack = step in listOf(ConnectStep.Code, ConnectStep.NewPassword, ConnectStep.KnownPassword)
    BackHandler(enabled = canGoBack && !busy) { viewModel.onBack() }
    // Local network access may have been allowed in Settings while away.
    LifecycleEventEffect(Lifecycle.Event.ON_RESUME) { viewModel.onResumed() }

    Scaffold(modifier) { padding ->
        Column(
            Modifier
                .fillMaxSize()
                .padding(padding)
                .consumeWindowInsets(padding)
                .imePadding()
                .verticalScroll(rememberScrollState())
                .padding(horizontal = 24.dp, vertical = 32.dp),
            verticalArrangement = Arrangement.spacedBy(24.dp),
        ) {
            when (step) {
                ConnectStep.Loading -> Box(Modifier.fillMaxWidth(), contentAlignment = Alignment.Center) {
                    CircularProgressIndicator()
                }
                else -> {
                    Text(stringResource(R.string.connect_title), style = MaterialTheme.typography.headlineSmall)
                    if (step == ConnectStep.Start) {
                        StartSections(
                            nearby = nearby,
                            invite = form.invite,
                            busy = busy,
                            onPick = viewModel::onPick,
                            onSearch = viewModel::onSearch,
                            onInviteChange = viewModel::onInviteChanged,
                            onScan = { scanInvite(context, viewModel::onInviteScanned, viewModel::onScanFailed) },
                        )
                    } else {
                        StepFields(
                            step = step,
                            form = form,
                            serverName = serverName,
                            busy = busy,
                            onCodeChange = viewModel::onCodeChanged,
                            onPasswordChange = viewModel::onPasswordChanged,
                            onRepeatChange = viewModel::onRepeatChanged,
                        )
                    }
                    notice?.let { NoticeView(noticeText(it.message, serverName)) }
                    Actions(
                        step,
                        notice,
                        busy,
                        canGoBack,
                        onContinue = viewModel::onContinue,
                        onBack = viewModel::onBack,
                        onDeleteDownloads = viewModel::onDeleteDownloads,
                    )
                }
            }
        }
    }
}

/** The first step: servers found nearby, then an invite to paste or scan. */
@Composable
private fun StartSections(
    nearby: Nearby,
    invite: String,
    busy: Boolean,
    onPick: (FoundServer) -> Unit,
    onSearch: () -> Unit,
    onInviteChange: (String) -> Unit,
    onScan: () -> Unit,
) {
    val context = LocalContext.current
    NearbySection(
        nearby = nearby,
        enabled = !busy,
        onPick = onPick,
        onSearch = onSearch,
        onOpenSettings = {
            context.startActivity(Intent(Settings.ACTION_APPLICATION_DETAILS_SETTINGS, "package:${context.packageName}".toUri()))
        },
    )
    InviteSection(invite, enabled = !busy, onInviteChange = onInviteChange, onScan = onScan)
}

private fun scanInvite(context: Context, onScanned: (String) -> Unit, onFailed: () -> Unit) {
    GmsBarcodeScanning.getClient(context, ScanQrOnly)
        .startScan()
        .addOnSuccessListener { code -> code.rawValue?.let(onScanned) }
        .addOnFailureListener { onFailed() }
}

@Composable
private fun StepFields(
    step: ConnectStep,
    form: Form,
    serverName: String?,
    busy: Boolean,
    onCodeChange: (String) -> Unit,
    onPasswordChange: (String) -> Unit,
    onRepeatChange: (String) -> Unit,
    modifier: Modifier = Modifier,
) {
    val name = serverName.orEmpty()
    val (title, note) = when (step) {
        ConnectStep.Code -> R.string.connect_code_title to stringResource(R.string.connect_code_note, name)
        ConnectStep.NewPassword -> R.string.connect_new_password_title to stringResource(R.string.connect_new_password_note, name)
        else -> R.string.connect_known_password_title to stringResource(R.string.connect_known_password_note, name)
    }
    Column(modifier, verticalArrangement = Arrangement.spacedBy(12.dp)) {
        Text(stringResource(title), style = MaterialTheme.typography.titleMedium)
        Text(note, style = MaterialTheme.typography.bodyMedium, color = MaterialTheme.colorScheme.onSurfaceVariant)
        if (step == ConnectStep.Code) {
            OutlinedTextField(
                value = form.code,
                onValueChange = onCodeChange,
                enabled = !busy,
                singleLine = true,
                label = { Text(stringResource(R.string.connect_code_field)) },
                keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Number),
                modifier = Modifier.fillMaxWidth(),
            )
        } else {
            PasswordField(form.password, R.string.connect_password_field, busy, onPasswordChange)
            if (step == ConnectStep.NewPassword) {
                PasswordField(form.repeat, R.string.connect_repeat_field, busy, onRepeatChange)
            }
        }
    }
}

@Composable
private fun PasswordField(value: String, label: Int, busy: Boolean, onChange: (String) -> Unit, modifier: Modifier = Modifier) {
    OutlinedTextField(
        value = value,
        onValueChange = onChange,
        enabled = !busy,
        singleLine = true,
        label = { Text(stringResource(label)) },
        visualTransformation = PasswordVisualTransformation(),
        keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Password),
        modifier = modifier.fillMaxWidth(),
    )
}

@Composable
private fun Actions(
    step: ConnectStep,
    notice: Notice?,
    busy: Boolean,
    canGoBack: Boolean,
    onContinue: () -> Unit,
    onBack: () -> Unit,
    onDeleteDownloads: () -> Unit,
    modifier: Modifier = Modifier,
) {
    // Another account's downloads go before this one is saved: the main button deletes them.
    val deletes = notice?.message == ConnectMessage.OtherDownloads || notice?.message == ConnectMessage.NotDeleted
    val label = when {
        deletes -> R.string.connect_delete_downloads
        notice?.canRetry == true -> R.string.connect_retry
        step == ConnectStep.Start || step == ConnectStep.Code -> R.string.connect_continue
        else -> R.string.connect_connect
    }
    Row(modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(12.dp, Alignment.End)) {
        if (canGoBack) TextButton(onClick = onBack, enabled = !busy) { Text(stringResource(R.string.connect_back)) }
        Button(onClick = if (deletes) onDeleteDownloads else onContinue, enabled = !busy) { Text(stringResource(label)) }
    }
}
