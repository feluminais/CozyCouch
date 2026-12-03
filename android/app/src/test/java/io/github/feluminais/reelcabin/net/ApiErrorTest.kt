package io.github.feluminais.reelcabin.net

import io.github.feluminais.reelcabin.core.AppError
import io.github.feluminais.reelcabin.core.Outcome
import kotlinx.coroutines.test.runTest
import org.junit.Test
import kotlin.coroutines.cancellation.CancellationException
import kotlin.test.assertEquals
import kotlin.test.assertFailsWith
import kotlin.test.assertIs

class ApiErrorTest {
    @Test
    fun ApiCall_MapsEachExceptionToItsAppError() = runTest {
        assertEquals(Outcome.Ok(5), apiCall { 5 })
        assertEquals(Outcome.Err(AppError.SignedOut), apiCall { throw ApiException(ApiErrorCode.Unauthorized) })
        assertEquals(Outcome.Err(AppError.VersionMismatch), apiCall { throw ApiException(ApiErrorCode.VersionMismatch) })
        assertEquals(Outcome.Err(AppError.Api(ApiErrorCode.WrongCode)), apiCall { throw ApiException(ApiErrorCode.WrongCode) })
        assertEquals(Outcome.Err(AppError.Unreachable()), apiCall { throw ServerUnreachableException() })
        assertEquals(
            Outcome.Err(AppError.Unreachable(nothingListens = true)),
            apiCall { throw ServerUnreachableException(nothingListens = true) },
        )
        assertEquals(Outcome.Err(AppError.IdentityChanged), apiCall { throw IdentityChangedException() })

        val other = apiCall { error("a bug") }
        assertIs<AppError.Unknown>(assertIs<Outcome.Err>(other).error)
    }

    @Test
    fun ApiCall_RethrowsCancellation() = runTest {
        assertFailsWith<CancellationException> { apiCall { throw CancellationException("left the screen") } }
    }
}
