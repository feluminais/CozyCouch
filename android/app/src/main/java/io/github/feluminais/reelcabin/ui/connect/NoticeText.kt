package io.github.feluminais.reelcabin.ui.connect

import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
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
    Column(modifier, verticalArrangement = Arrangement.spacedBy(4.dp)) {
        Text(
            text.title,
            style = MaterialTheme.typography.titleSmall,
            color = if (isError) MaterialTheme.colorScheme.error else MaterialTheme.colorScheme.onSurface,
        )
        text.steps.forEach { Text(it, style = MaterialTheme.typography.bodyMedium) }
        text.why?.let {
            Text(
                it,
                style = MaterialTheme.typography.bodySmall,
                color = MaterialTheme.colorScheme.onSurfaceVariant,
                modifier = Modifier.padding(top = 4.dp),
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
    ConnectMessage.ScanFailed -> NoticeText(
        stringResource(R.string.connect_scan_failed),
        listOf(stringResource(R.string.connect_scan_failed_step)),
    )
    ConnectMessage.EnterCode -> NoticeText(stringResource(R.string.connect_enter_code))
    ConnectMessage.WrongCode -> NoticeText(
        stringResource(R.string.connect_wrong_code),
        listOf(stringResource(R.string.connect_wrong_code_step)),
    )
    ConnectMessage.DeadCode -> NoticeText(
        stringResource(R.string.connect_dead_code),
        listOf(stringResource(R.string.connect_step_new_code)),
        stringResource(R.string.connect_dead_code_why),
    )
    ConnectMessage.NoNearbyAnswer -> NoticeText(
        stringResource(R.string.connect_no_answer),
        listOf(stringResource(R.string.connect_step_same_network), stringResource(R.string.connect_step_keep_open)),
    )
    ConnectMessage.NotVerified -> NoticeText(
        stringResource(R.string.connect_not_verified),
        listOf(stringResource(R.string.connect_step_new_code), stringResource(R.string.connect_step_try_again)),
        stringResource(R.string.connect_not_verified_why),
    )
    ConnectMessage.Unreachable -> NoticeText(
        stringResource(R.string.connect_unreachable, serverName.orEmpty()),
        listOf(stringResource(R.string.connect_unreachable_step)),
    )
    ConnectMessage.IdentityChanged -> NoticeText(
        stringResource(R.string.connect_identity_changed),
        listOf(stringResource(R.string.connect_step_new_invite)),
    )
    ConnectMessage.InviteDead -> NoticeText(
        stringResource(R.string.connect_invite_dead),
        listOf(stringResource(R.string.connect_step_new_invite)),
    )
    ConnectMessage.Locked -> NoticeText(stringResource(R.string.connect_locked), listOf(stringResource(R.string.connect_locked_step)))
    ConnectMessage.Busy -> NoticeText(stringResource(R.string.connect_busy), listOf(stringResource(R.string.connect_busy_step)))
    ConnectMessage.Disabled -> NoticeText(
        stringResource(R.string.connect_disabled),
        listOf(stringResource(R.string.connect_disabled_step)),
    )
    ConnectMessage.PasswordTooShort -> NoticeText(
        pluralStringResource(
            R.plurals.connect_password_too_short,
            ConnectViewModel.MIN_PASSWORD_LENGTH,
            ConnectViewModel.MIN_PASSWORD_LENGTH,
        ),
    )
    ConnectMessage.PasswordTooEasy -> NoticeText(
        stringResource(R.string.connect_password_too_easy),
        listOf(stringResource(R.string.connect_password_too_easy_step)),
    )
    ConnectMessage.PasswordsDiffer -> NoticeText(stringResource(R.string.connect_passwords_differ))
    ConnectMessage.EnterPassword -> NoticeText(stringResource(R.string.connect_enter_password))
    ConnectMessage.WrongPassword -> NoticeText(
        stringResource(R.string.connect_wrong_password),
        listOf(stringResource(R.string.connect_step_try_again)),
    )
    ConnectMessage.Refused -> NoticeText(
        stringResource(R.string.connect_refused_by_server),
        listOf(stringResource(R.string.connect_step_try_again)),
    )
    ConnectMessage.SaveFailed -> NoticeText(
        stringResource(R.string.connect_save_failed),
        listOf(stringResource(R.string.connect_save_failed_step)),
    )
    ConnectMessage.OtherDownloads -> NoticeText(
        stringResource(R.string.connect_other_downloads),
        listOf(stringResource(R.string.connect_other_downloads_step)),
    )
    ConnectMessage.NotDeleted -> NoticeText(
        stringResource(R.string.connect_not_deleted),
        listOf(stringResource(R.string.connect_step_try_again)),
    )
    ConnectMessage.Failed -> NoticeText(stringResource(R.string.connect_failed), listOf(stringResource(R.string.connect_step_try_again)))
}
