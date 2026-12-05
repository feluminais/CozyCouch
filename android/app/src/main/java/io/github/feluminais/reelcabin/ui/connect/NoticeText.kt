package io.github.feluminais.reelcabin.ui.connect

import androidx.annotation.StringRes
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.padding
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.ui.Modifier
import androidx.compose.ui.res.pluralStringResource
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.unit.dp
import io.github.feluminais.reelcabin.R
import io.github.feluminais.reelcabin.connect.ConnectMessage
import io.github.feluminais.reelcabin.connect.ConnectViewModel
import io.github.feluminais.reelcabin.connect.Invite

/** A message as the screen shows it: what happened, what to do about it, and why, when that takes saying. */
internal class NoticeText(val title: String, val steps: List<String> = emptyList(), val why: String? = null)

@Composable
internal fun NoticeView(text: NoticeText, modifier: Modifier = Modifier, isError: Boolean = true) {
    Column(modifier, verticalArrangement = Arrangement.spacedBy(5.dp)) {
        Text(
            text.title,
            style = MaterialTheme.typography.titleSmall,
            color = if (isError) MaterialTheme.colorScheme.error else MaterialTheme.colorScheme.onSurface,
        )
        text.steps.forEach { step ->
            Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                Text("•", style = MaterialTheme.typography.bodyMedium, color = MaterialTheme.colorScheme.onSurfaceVariant)
                Text(step, style = MaterialTheme.typography.bodyMedium, color = MaterialTheme.colorScheme.onSurface)
            }
        }
        text.why?.let {
            Text(
                it,
                style = MaterialTheme.typography.bodySmall,
                color = MaterialTheme.colorScheme.onSurfaceVariant,
                modifier = Modifier.padding(top = 2.dp),
            )
        }
    }
}

@Composable
internal fun noticeText(message: ConnectMessage, serverName: String?): NoticeText = when (message) {
    ConnectMessage.NotAnInvite -> NoticeText(
        stringResource(R.string.connect_not_an_invite),
        listOf(stringResource(R.string.connect_not_an_invite_step, Invite.PREFIX)),
    )
    ConnectMessage.ScanFailed -> notice(R.string.connect_scan_failed, R.string.connect_scan_failed_step)
    ConnectMessage.EnterCode -> notice(R.string.connect_enter_code)
    ConnectMessage.WrongCode -> notice(R.string.connect_wrong_code, R.string.connect_wrong_code_step)
    ConnectMessage.DeadCode -> notice(R.string.connect_dead_code, R.string.connect_step_new_code, why = R.string.connect_dead_code_why)
    ConnectMessage.NoNearbyAnswer -> notice(R.string.connect_no_answer, R.string.connect_step_same_network, R.string.connect_step_keep_open)
    ConnectMessage.NotVerified -> notice(
        R.string.connect_not_verified,
        R.string.connect_step_new_code,
        R.string.connect_step_try_again,
        why = R.string.connect_not_verified_why,
    )
    ConnectMessage.Unreachable -> NoticeText(
        stringResource(R.string.connect_unreachable, serverName.orEmpty()),
        listOf(stringResource(R.string.connect_unreachable_step)),
    )
    ConnectMessage.IdentityChanged -> notice(R.string.connect_identity_changed, R.string.connect_step_new_invite)
    ConnectMessage.InviteDead -> notice(R.string.connect_invite_dead, R.string.connect_step_new_invite)
    ConnectMessage.Locked -> notice(R.string.connect_locked, R.string.connect_locked_step)
    ConnectMessage.Busy -> notice(R.string.connect_busy, R.string.connect_busy_step)
    ConnectMessage.Disabled -> notice(R.string.connect_disabled, R.string.connect_disabled_step)
    ConnectMessage.PasswordTooShort -> NoticeText(
        pluralStringResource(
            R.plurals.connect_password_too_short,
            ConnectViewModel.MIN_PASSWORD_LENGTH,
            ConnectViewModel.MIN_PASSWORD_LENGTH,
        ),
    )
    ConnectMessage.PasswordTooEasy -> notice(R.string.connect_password_too_easy, R.string.connect_password_too_easy_step)
    ConnectMessage.PasswordsDiffer -> notice(R.string.connect_passwords_differ)
    ConnectMessage.EnterPassword -> notice(R.string.connect_enter_password)
    ConnectMessage.WrongPassword -> notice(R.string.connect_wrong_password, R.string.connect_step_try_again)
    ConnectMessage.Refused -> notice(R.string.connect_refused_by_server, R.string.connect_step_try_again)
    ConnectMessage.SaveFailed -> notice(R.string.connect_save_failed, R.string.connect_save_failed_step)
    ConnectMessage.OtherDownloads -> notice(R.string.connect_other_downloads, R.string.connect_other_downloads_step)
    ConnectMessage.NotDeleted -> notice(R.string.connect_not_deleted, R.string.connect_step_try_again)
    ConnectMessage.Failed -> notice(R.string.connect_failed, R.string.connect_step_try_again)
}

/** A notice whose strings take no arguments. */
@Composable
private fun notice(@StringRes title: Int, @StringRes vararg steps: Int, @StringRes why: Int? = null): NoticeText =
    NoticeText(stringResource(title), steps.map { stringResource(it) }, why?.let { stringResource(it) })
