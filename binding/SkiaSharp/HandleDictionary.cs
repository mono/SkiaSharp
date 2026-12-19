#nullable disable

using System;
using System.Collections.Generic;
using System.Threading;
using System.Runtime.InteropServices;
#if THROW_OBJECT_EXCEPTIONS
using System.Collections.Concurrent;
#endif
using SkiaSharp.Internals;

namespace SkiaSharp
{
	internal static class HandleDictionary
	{
		private static readonly Type SkipObjectRegistrationType = typeof (ISKSkipObjectRegistration);

		// Whether a given wrapper type skips registration in the global dictionary is a compile-time
		// invariant (it depends only on whether the type implements ISKSkipObjectRegistration), yet the
		// original code re-evaluated it with a reflection call (Type.IsAssignableFrom) on EVERY
		// GetObject/GetOrAddObject/GetInstance — i.e. on every native-object wrap. Cache the result per
		// TSkiaObject in a generic static holder so the reflection runs exactly once per type and every
		// subsequent lookup is a plain static-field read. Behaviour is identical: the cached value is
		// exactly what IsAssignableFrom returned.
		internal static class SkipObjectRegistration<TSkiaObject>
			where TSkiaObject : SKObject
		{
			internal static readonly bool Value =
				SkipObjectRegistrationType.IsAssignableFrom (typeof (TSkiaObject));
		}

#if THROW_OBJECT_EXCEPTIONS
		internal static readonly ConcurrentBag<Exception> exceptions = new ConcurrentBag<Exception> ();
#endif
		internal static readonly Dictionary<IntPtr, WeakReference> instances = new Dictionary<IntPtr, WeakReference> ();

#if DEBUG
		internal static readonly Dictionary<IntPtr, string> stackTraces = new Dictionary<IntPtr, string> ();
#endif

		internal static readonly IPlatformLock instancesLock = PlatformLock.Create ();

		/// <summary>Retrieve the living instance if there is one, or null if not.</summary>
		/// <returns>The instance if it is alive, or null if there is none.</returns>
		internal static bool GetInstance<TSkiaObject> (IntPtr handle, out TSkiaObject instance)
			where TSkiaObject : SKObject
		{
			if (handle == IntPtr.Zero) {
				instance = null;
				return false;
			}

			if (SkipObjectRegistration<TSkiaObject>.Value) {
				instance = null;
				return false;
			}

			instancesLock.EnterReadLock ();
			try {
				return GetInstanceNoLocks (handle, out instance);
			} finally {
				instancesLock.ExitReadLock ();
			}
		}

		/// <summary>Retrieve or create an instance for the native handle.</summary>
		/// <returns>The instance, or null if the handle was null.</returns>
		internal static TSkiaObject GetOrAddObject<TSkiaObject> (IntPtr handle, bool owns, bool unrefExisting, Func<IntPtr, bool, TSkiaObject> objectFactory)
			where TSkiaObject : SKObject =>
			GetOrAddObject (handle, owns, unrefExisting, disposeProtected: false, immortalSingleton: false, objectFactory);

		internal static TSkiaObject GetOrAddImmortalSingleton<TSkiaObject> (IntPtr handle, bool owns, bool unrefExisting, Func<IntPtr, bool, TSkiaObject> objectFactory)
			where TSkiaObject : SKObject =>
			GetOrAddObject (handle, owns, unrefExisting, disposeProtected: true, immortalSingleton: true, objectFactory);

		/// <summary>Retrieve or create an instance for the native handle. When<paramref name="disposeProtected" />is true, IgnorePublicDispose is set via PreventPublicDisposal on the wrapper that is returned (whether an existing one was found or a new one was created). This is safe because this method holds the upgradeable-read lock for its whole duration, which is mutually exclusive with the write lock public Dispose() holds around its IgnorePublicDispose check — so the flag set cannot race a concurrent public disposal. (PreventPublicDisposal itself takes no lock.)</summary>
		/// <returns>The instance, or null if the handle was null.</returns>
		internal static TSkiaObject GetOrAddObject<TSkiaObject> (IntPtr handle, bool owns, bool unrefExisting, bool disposeProtected, Func<IntPtr, bool, TSkiaObject> objectFactory)
			where TSkiaObject : SKObject
			=> GetOrAddObject (handle, owns, unrefExisting, disposeProtected, immortalSingleton: false, objectFactory);

		internal static TSkiaObject GetOrAddObject<TSkiaObject> (IntPtr handle, bool owns, bool unrefExisting, bool disposeProtected, bool immortalSingleton, Func<IntPtr, bool, TSkiaObject> objectFactory)
			where TSkiaObject : SKObject
		{
			if (handle == IntPtr.Zero)
				return null;

			if (SkipObjectRegistration<TSkiaObject>.Value) {
#if THROW_OBJECT_EXCEPTIONS
				throw new InvalidOperationException (
					$"For some reason, the object was constructed using a factory function instead of the constructor. " +
					$"H: {handle.ToString ("x")} Type: {typeof (TSkiaObject)}");
#else
				return objectFactory.Invoke (handle, owns);
#endif
			}

			instancesLock.EnterUpgradeableReadLock ();
			try {
				if (GetInstanceNoLocks<TSkiaObject> (handle, out var instance)) {
					// some object get automatically referenced on the native side,
					// but managed code just has the same reference
					if (unrefExisting && instance is ISKReferenceCounted refcnt) {
#if THROW_OBJECT_EXCEPTIONS
						if (refcnt.GetReferenceCount () == 1)
							throw new InvalidOperationException (
								$"About to unreference an object that has no references. " +
								$"H: {handle.ToString ("x")} Type: {instance.GetType ()}");
#endif
						refcnt.SafeUnRef ();
					}

					if (immortalSingleton)
						instance.MakeImmortalSingleton ();
					else if (disposeProtected)
						// Safe against a concurrent PUBLIC Dispose: it holds the write lock, which is
						// mutually exclusive with the upgradeable-read lock held here. Internal Dispose
						// paths don't affect the flag's purpose, and no dispose-protected target can be
						// internally disposed concurrently either (see PreventPublicDisposal's guard).
						instance.PreventPublicDisposal ();

					return instance;
				}

				var obj = objectFactory.Invoke (handle, owns);

				// Cannot race with a concurrent public Dispose call. same reasoning as above.
				if (obj is not null) {
					if (immortalSingleton)
						obj.MakeImmortalSingleton ();
					else if (disposeProtected)
						obj.PreventPublicDisposal ();
				}

				return obj;
			} finally {
				instancesLock.ExitUpgradeableReadLock ();
			}
		}

		private static bool GetInstanceNoLocks<TSkiaObject> (IntPtr handle, out TSkiaObject instance)
			where TSkiaObject : SKObject
		{
			if (instances.TryGetValue (handle, out var weak) && weak.IsAlive) {
				if (weak.Target is TSkiaObject match) {
					if (!match.IsDisposed) {
						instance = match;
						return true;
					}
#if THROW_OBJECT_EXCEPTIONS
				} else if (weak.Target is SKObject obj) {
					if (!obj.IsDisposed && obj.OwnsHandle) {
						throw new InvalidOperationException (
							$"A managed object exists for the handle, but is not the expected type. " +
							$"H: {handle.ToString ("x")} Type: ({obj.GetType ()}, {typeof (TSkiaObject)})");
					}
				} else if (weak.Target is object o) {
					throw new InvalidOperationException (
						$"An unknown object exists for the handle when trying to fetch an instance. " +
						$"H: {handle.ToString ("x")} Type: ({o.GetType ()}, {typeof (TSkiaObject)})");
#endif
				}
			}

			instance = null;
			return false;
		}

		/// <summary>Registers the specified instance with the dictionary.</summary>
		internal static void RegisterHandle (IntPtr handle, SKObject instance)
		{
			if (handle == IntPtr.Zero || instance == null)
				return;

			if (instance is ISKSkipObjectRegistration)
				return;

			SKObject objectToDispose = null;

			instancesLock.EnterWriteLock ();
			try {
				if (instances.TryGetValue (handle, out var oldValue) && oldValue.Target is SKObject obj && !obj.IsDisposed) {
#if THROW_OBJECT_EXCEPTIONS
					if (obj.OwnsHandle) {
						// a mostly recoverable error
						// if there is a managed object, then maybe something happened and the native object is dead
						throw new InvalidOperationException (
							$"A managed object already exists for the specified native object. " +
							$"H: {handle.ToString ("x")} Type: ({obj.GetType ()}, {instance.GetType ()})");
					}
#endif
					// this means the ownership was handed off to a native object, so clean up the managed side
					objectToDispose = obj;
				}

				instances[handle] = new WeakReference (instance);
#if DEBUG
				stackTraces[handle] = Environment.StackTrace;
#endif
			} finally {
				instancesLock.ExitWriteLock ();
			}

			// dispose the object we just replaced
			objectToDispose?.DisposeInternal ();
		}

		/// <summary>Removes the registered instance from the dictionary.</summary>
		internal static void DeregisterHandle (IntPtr handle, SKObject instance)
		{
			if (handle == IntPtr.Zero)
				return;

			if (instance is ISKSkipObjectRegistration)
				return;

			instancesLock.EnterWriteLock ();
			try {
				var existed = instances.TryGetValue (handle, out var weak);
				if (existed && (!weak.IsAlive || weak.Target == instance)) {
					instances.Remove (handle);
#if DEBUG
					stackTraces.Remove (handle);
#endif
				} else {
#if THROW_OBJECT_EXCEPTIONS
					InvalidOperationException ex = null;
					if (!existed) {
						// the object may have been replaced

						if (!instance.IsDisposed) {
							// recoverable error
							// there was no object there, but we are still alive
							ex = new InvalidOperationException (
								$"A managed object did not exist for the specified native object. " +
								$"H: {handle.ToString ("x")} Type: {instance.GetType ()}");
						}
					} else if (weak.Target is SKObject o && o != instance) {
						// there was an object in the dictionary, but it was NOT this object

						if (!instance.IsDisposed) {
							// recoverable error
							// there was a new living object there, but we are still alive
							ex = new InvalidOperationException (
								$"Trying to remove a different object with the same native handle. " +
								$"H: {handle.ToString ("x")} Type: ({o.GetType ()}, {instance.GetType ()})");
						}
					}
					if (ex != null) {
						if (instance.fromFinalizer)
							exceptions.Add (ex);
						else
							throw ex;
					}
#endif
				}
			} finally {
				instancesLock.ExitWriteLock ();
			}
		}
	}



}
